using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using AllenNeuralDynamics.Core.Design;
using Bonsai;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.AindManipulator.Design
{
    /// <summary>
    /// Represents an operator that draws the manipulator controls on every frame tick: position,
    /// an X/Z joystick, Y1/Y2 throttles (yoked or separate), Home, Go to initial position,
    /// Move to and Stop.
    /// </summary>
    /// <remarks>
    /// Motion controls start locked until the axes are homed. Unlocking before homing asks for
    /// confirmation. Stop always works. Releasing a control stops the motion; so does closing
    /// the visualizer.
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws the manipulator controls on every frame tick and sends the commands to the channel. Source1 = the frame tick of a Bonsai.ImGui visualizer builder; Source2 = the ManipulatorChannel. Emits every command sent.")]
    public class AindManipulatorVisualizer
    {
        static readonly double[] SpeedOptions = { 0.1, 0.5, 2 };
        static readonly double[] StepOptions = { 0.01, 0.1, 1 };

        /// <summary>Gets or sets the name shown in the title bar. Empty to use the channel name.</summary>
        [Description("The name of the manipulator, shown in the title bar. Empty to use the channel name.")]
        public string Name { get; set; }

        /// <summary>Gets or sets whether the controls are drawn.</summary>
        [Description("Whether the controls are drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets the speed at full deflection, in mm/s.</summary>
        [Category("Jog")]
        [Description("The speed at full deflection, in mm/s.")]
        public double MaxSpeed { get; set; } = 0.5;

        /// <summary>Gets or sets the step size in step mode, in mm.</summary>
        [Category("Jog")]
        [Description("The step size in step mode, in mm.")]
        public double StepSize { get; set; } = 0.1;

        /// <summary>Gets or sets how far ahead of the position a jog target may be, in seconds of travel.</summary>
        [Category("Jog")]
        [Description("How far ahead of the measured position a jog target may be, in seconds of travel. Bounds how far the motor coasts if the UI freezes.")]
        public double Lead { get; set; } = 0.3;

        /// <summary>Gets or sets the interval between jog moves, in seconds.</summary>
        [Category("Jog")]
        [Description("The interval between jog moves, in seconds.")]
        public double UpdateInterval { get; set; } = 0.05;

        /// <summary>
        /// Draws the controls on every notification of <paramref name="frames"/> and sends the
        /// commands to the latest channel.
        /// </summary>
        /// <returns>Every command sent.</returns>
        public IObservable<ManipulatorCommand> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<ManipulatorChannel> channel)
        {
            return Observable.Create<ManipulatorCommand>(observer =>
            {
                var latest = new Latest<ManipulatorChannel>();
                var panel = new ManipulatorPanel(this);
                var channelSubscription = latest.Track(channel, observer.OnError);
                var framesSubscription = frames.Subscribe(
                    _ =>
                    {
                        ImGuiDpi.Apply();
                        var target = latest.Value;
                        var commands = panel.Draw(target, Visible);
                        foreach (var command in commands)
                        {
                            target?.Send(command);
                            observer.OnNext(command);
                        }
                    },
                    observer.OnError,
                    observer.OnCompleted);
                return new CompositeDisposable(
                    channelSubscription,
                    framesSubscription,
                    Disposable.Create(() =>
                    {
                        // Never leave a jog running when the UI goes away.
                        var stop = panel.Release();
                        if (stop != null) latest.Value?.Send(stop);
                    }));
            });
        }

        internal sealed class ManipulatorPanel
        {
            const string UnlockPopup = "Unlock before homing?##ManipulatorUnlock";
            const string MoveToPopup = "Move to##ManipulatorMoveTo";

            readonly AindManipulatorVisualizer settings;
            readonly ManipulatorControl control = new ManipulatorControl();
            readonly Stopwatch clock = Stopwatch.StartNew();
            readonly List<ManipulatorCommand> commands = new List<ManipulatorCommand>();
            ManipulatorPosition moveTarget = new ManipulatorPosition();
            Vector2 stick;
            float throttle1;
            float throttle2;
            bool yoked = true;
            double lastFrame;

            public ManipulatorPanel(AindManipulatorVisualizer settings)
            {
                this.settings = settings;
            }

            internal ManipulatorControl Control => control;

            public ManipulatorCommand Release() => control.Release();

            public List<ManipulatorCommand> Draw(ManipulatorChannel channel, bool visible)
            {
                commands.Clear();
                var now = clock.Elapsed.TotalSeconds;
                var elapsed = lastFrame > 0 ? now - lastFrame : 0;
                lastFrame = now;

                control.Jog.MaxSpeed = settings.MaxSpeed;
                control.Jog.Lead = settings.Lead;
                control.Jog.UpdateInterval = settings.UpdateInterval;
                control.StepSize = settings.StepSize;

                var state = channel?.LatestState;
                if (visible) DrawPanel(channel, state);
                else stick = Vector2.Zero;

                var deflection = new ManipulatorPosition
                {
                    X = stick.X,
                    Z = stick.Y,
                    Y1 = throttle1,
                    Y2 = yoked ? throttle1 : throttle2
                };
                var motion = new List<ManipulatorCommand>();
                control.Update(state, deflection, elapsed, motion);
                commands.InsertRange(0, motion);
                return new List<ManipulatorCommand>(commands);
            }

            void DrawPanel(ManipulatorChannel channel, ManipulatorState state)
            {
                var name = !string.IsNullOrEmpty(settings.Name) ? settings.Name : channel?.Name;
                DrawTitle(string.IsNullOrEmpty(name) ? "Manipulator" : name, state);
                if (state == null)
                {
                    ImGui.TextDisabled(channel == null ? "Waiting for the manipulator channel…" : "Waiting for the manipulator…");
                    stick = Vector2.Zero;
                    throttle1 = throttle2 = 0;
                    return;
                }

                DrawPositions(state);
                ImGui.Spacing();

                var locked = control.IsLocked(state) || state.IsHoming;
                ImGui.BeginDisabled(locked);
                DrawControls(state);
                ImGui.EndDisabled();
                if (locked)
                {
                    stick = Vector2.Zero;
                    throttle1 = throttle2 = 0;
                }

                ImGui.Spacing();
                DrawOptions();
                ImGui.Separator();
                DrawActions(state, locked);
            }

            void DrawTitle(string name, ManipulatorState state)
            {
                ImGui.PushFont(ImGui.GetFont(), AindImGuiStyle.FontSize * 1.5f);
                ImGui.TextUnformatted(name);
                ImGui.PopFont();

                ImGui.SameLine();
                if (state == null)
                {
                    ImGuiWidgets.Pill("No data", ImGuiWidgets.Muted, false);
                    return;
                }
                ImGuiWidgets.Pill(state.IsHomed ? "Homed" : "Not homed", state.IsHomed ? ImGuiWidgets.Good : ImGuiWidgets.Warning, true);
                ImGui.SameLine();
                var motion = state.IsHoming ? "Homing" : state.IsMoving ? "Moving" : "Idle";
                ImGuiWidgets.Pill(motion, state.IsHoming || state.IsMoving ? ImGuiWidgets.Primary : ImGuiWidgets.Muted, state.IsHoming || state.IsMoving);

                ImGui.SameLine();
                var locked = control.IsLocked(state);
                if (ImGuiWidgets.Pill(locked ? "Locked" : "Unlocked", locked ? ImGuiWidgets.Warning : ImGuiWidgets.Good, locked))
                {
                    if (!locked) control.Lock();
                    else if (!control.Unlock(state, confirmed: false)) ImGui.OpenPopup(UnlockPopup);
                }
                ImGuiWidgets.Tooltip(locked ? "Click to unlock the motion controls." : "Click to lock the motion controls.");
                DrawUnlockPopup(state);
            }

            void DrawUnlockPopup(ManipulatorState state)
            {
                if (!ImGui.BeginPopupModal(UnlockPopup, ImGuiWindowFlags.AlwaysAutoResize)) return;
                ImGui.TextUnformatted("The manipulator is not homed.");
                ImGui.TextUnformatted("Positions may be wrong and limits are not known. Unlock anyway?");
                ImGui.Spacing();
                var width = ImGuiDpi.FitWidth("Unlock anyway", 110f);
                if (ImGuiWidgets.ColoredButton("Unlock anyway", ImGuiWidgets.Danger, new Vector2(width, 0)))
                {
                    control.Unlock(state, confirmed: true);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            static void DrawPositions(ManipulatorState state)
            {
                var width = ImGui.GetContentRegionAvail().X / Math.Max(1, state.Axes.Count) - ImGui.GetStyle().ItemSpacing.X;
                var height = ImGui.GetTextLineHeightWithSpacing() * 2 + ImGui.GetStyle().WindowPadding.Y * 2;
                var first = true;
                foreach (var axis in state.Axes)
                {
                    if (!first) ImGui.SameLine();
                    first = false;
                    ImGuiWidgets.Tile("##position" + axis, axis + " (mm)", state.Position[axis].ToString("F3", CultureInfo.InvariantCulture), new Vector4(1, 1, 1, 1), new Vector2(width, height));
                }
            }

            void DrawControls(ManipulatorState state)
            {
                var hasX = state.Axes.Contains(Axis.X);
                var hasZ = state.Axes.Contains(Axis.Z);
                var hasY1 = state.Axes.Contains(Axis.Y1);
                var hasY2 = state.Axes.Contains(Axis.Y2);
                var size = ImGuiDpi.Px(150f);

                if (hasX || hasZ)
                {
                    stick = Joystick("##joystick", size, hasX, hasZ);
                    ImGui.SameLine();
                }
                else stick = Vector2.Zero;

                if (hasY1)
                {
                    throttle1 = Throttle("##y1", "Y1", size);
                    ImGui.SameLine();
                }
                else throttle1 = 0;

                if (hasY2)
                {
                    ImGui.BeginGroup();
                    if (yoked) Throttle("##y2", "Y2", size, throttle1, interactive: false);
                    else throttle2 = Throttle("##y2", "Y2", size);
                    ImGui.EndGroup();
                    if (hasY1)
                    {
                        ImGui.SameLine();
                        ImGui.Checkbox("Yoked", ref yoked);
                        ImGuiWidgets.Tooltip("Move Y1 and Y2 together, keeping their offset.");
                    }
                }
                if (!hasY2 || yoked) throttle2 = 0;
            }

            void DrawOptions()
            {
                ImGui.TextColored(ImGuiWidgets.Muted, "Mode");
                ImGui.SameLine();
                if (ImGuiWidgets.Pill("Velocity", ImGuiWidgets.Primary, control.Mode == ManipulatorJogMode.Velocity)) control.Mode = ManipulatorJogMode.Velocity;
                ImGui.SameLine();
                if (ImGuiWidgets.Pill("Step", ImGuiWidgets.Primary, control.Mode == ManipulatorJogMode.Step)) control.Mode = ManipulatorJogMode.Step;
                ImGui.SameLine();
                if (control.Mode == ManipulatorJogMode.Velocity)
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, "Max speed");
                    foreach (var option in SpeedOptions)
                    {
                        ImGui.SameLine();
                        if (ImGuiWidgets.Pill(option.ToString(CultureInfo.InvariantCulture) + " mm/s", ImGuiWidgets.Primary, Math.Abs(settings.MaxSpeed - option) < 1e-9)) settings.MaxSpeed = option;
                    }
                }
                else
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, "Step");
                    foreach (var option in StepOptions)
                    {
                        ImGui.SameLine();
                        if (ImGuiWidgets.Pill(option.ToString(CultureInfo.InvariantCulture) + " mm", ImGuiWidgets.Primary, Math.Abs(settings.StepSize - option) < 1e-9)) settings.StepSize = option;
                    }
                }
            }

            void DrawActions(ManipulatorState state, bool locked)
            {
                var height = Math.Max(ImGui.GetFrameHeight() * 1.5f, ImGuiDpi.Px(32f));
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var width = (ImGui.GetContentRegionAvail().X - 3 * spacing) / 4;

                ImGui.BeginDisabled(state.IsHoming);
                if (ImGui.Button("Home", new Vector2(width, height))) commands.Add(ManipulatorCommand.Home());
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip("Home all axes. Homing unlocks the controls.");

                ImGui.SameLine();
                ImGui.BeginDisabled(locked);
                if (ImGui.Button("Go to init", new Vector2(width, height))) commands.Add(ManipulatorCommand.GoToInitialPosition());
                ImGuiWidgets.Tooltip("Move to the initial position of the calibration.");
                ImGui.SameLine();
                if (ImGui.Button("Move to…", new Vector2(width, height)))
                {
                    moveTarget = ManipulatorCommand.MoveTo(state.Position).Position;
                    ImGui.OpenPopup(MoveToPopup);
                }
                ImGui.EndDisabled();
                DrawMoveToPopup(state);

                ImGui.SameLine();
                // Stop always works, even while locked or homing.
                if (ImGuiWidgets.ColoredButton("STOP", ImGuiWidgets.Danger, new Vector2(width, height)))
                {
                    var stop = control.Release();
                    commands.Add(stop ?? ManipulatorCommand.Stop());
                    stick = Vector2.Zero;
                    throttle1 = throttle2 = 0;
                }
            }

            void DrawMoveToPopup(ManipulatorState state)
            {
                if (!ImGui.BeginPopupModal(MoveToPopup, ImGuiWindowFlags.AlwaysAutoResize)) return;
                foreach (var axis in state.Axes)
                {
                    var value = moveTarget[axis];
                    ImGui.SetNextItemWidth(ImGuiDpi.Px(120f));
                    if (ImGui.InputDouble(axis + " (mm)", ref value, 0.1, 1, "%.3f")) moveTarget[axis] = value;
                    if (state.TryGetLimits(axis, out var min, out var max) && (value < min || value > max))
                    {
                        ImGui.SameLine();
                        ImGui.TextColored(ImGuiWidgets.Warning, $"outside {min:F2} to {max:F2}");
                    }
                }
                ImGui.Spacing();
                var width = ImGuiDpi.FitWidth("Cancel", 80f);
                if (ImGuiWidgets.ColoredButton("Move", ImGuiWidgets.Primary, new Vector2(width, 0)))
                {
                    commands.Add(ManipulatorCommand.MoveTo(moveTarget));
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            // A square pad. Returns the deflection (x right, y up), from -1 to 1, while dragged; zero otherwise.
            static Vector2 Joystick(string id, float size, bool enableX, bool enableY)
            {
                var origin = ImGui.GetCursorScreenPos();
                ImGui.InvisibleButton(id, new Vector2(size, size));
                var center = origin + new Vector2(size / 2, size / 2);
                var radius = size / 2 - ImGuiDpi.Px(12f);
                var value = Vector2.Zero;
                if (ImGui.IsItemActive())
                {
                    var delta = (ImGui.GetIO().MousePos - center) / Math.Max(1f, radius);
                    if (delta.Length() > 1) delta = Vector2.Normalize(delta);
                    value = new Vector2(enableX ? delta.X : 0, enableY ? -delta.Y : 0);
                }

                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(origin, origin + new Vector2(size, size), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.TileColor), ImGuiDpi.Px(6f));
                var line = ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.4f);
                draw.AddLine(new Vector2(center.X, origin.Y + ImGuiDpi.Px(6f)), new Vector2(center.X, origin.Y + size - ImGuiDpi.Px(6f)), line);
                draw.AddLine(new Vector2(origin.X + ImGuiDpi.Px(6f), center.Y), new Vector2(origin.X + size - ImGuiDpi.Px(6f), center.Y), line);
                draw.AddCircle(center, radius, line);
                var muted = ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted);
                draw.AddText(new Vector2(center.X + ImGuiDpi.Px(4f), origin.Y + ImGuiDpi.Px(2f)), muted, "+Z");
                draw.AddText(new Vector2(origin.X + size - ImGuiDpi.Px(22f), center.Y + ImGuiDpi.Px(2f)), muted, "+X");
                var knob = center + new Vector2(value.X, -value.Y) * radius;
                var color = ImGui.IsItemActive() ? ImGuiWidgets.Primary : ImGuiWidgets.Muted;
                draw.AddCircleFilled(knob, ImGuiDpi.Px(10f), ImGui.ColorConvertFloat4ToU32(color));
                return value;
            }

            // A vertical throttle. Returns the deflection (up positive), from -1 to 1, while dragged; zero otherwise.
            static float Throttle(string id, string label, float height, float shown = 0, bool interactive = true)
            {
                var width = ImGuiDpi.Px(36f);
                ImGui.BeginGroup();
                var origin = ImGui.GetCursorScreenPos();
                ImGui.InvisibleButton(id, new Vector2(width, height));
                var center = origin.Y + height / 2;
                var travel = height / 2 - ImGuiDpi.Px(8f);
                var value = shown;
                var active = interactive && ImGui.IsItemActive();
                if (active)
                {
                    value = Math.Max(-1f, Math.Min(1f, (center - ImGui.GetIO().MousePos.Y) / Math.Max(1f, travel)));
                }
                else if (interactive)
                {
                    value = 0;
                }

                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(origin, origin + new Vector2(width, height), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.TileColor), ImGuiDpi.Px(6f));
                draw.AddLine(new Vector2(origin.X + ImGuiDpi.Px(4f), center), new Vector2(origin.X + width - ImGuiDpi.Px(4f), center), ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.4f));
                var y = center - value * travel;
                var color = active || (!interactive && value != 0) ? ImGuiWidgets.Primary : ImGuiWidgets.Muted;
                draw.AddRectFilled(new Vector2(origin.X + ImGuiDpi.Px(4f), y - ImGuiDpi.Px(5f)), new Vector2(origin.X + width - ImGuiDpi.Px(4f), y + ImGuiDpi.Px(5f)), ImGui.ColorConvertFloat4ToU32(color), ImGuiDpi.Px(3f));
                var labelSize = ImGui.CalcTextSize(label);
                ImGui.SetCursorScreenPos(new Vector2(origin.X + (width - labelSize.X) / 2, origin.Y + height + ImGui.GetStyle().ItemSpacing.Y));
                ImGui.TextUnformatted(label);
                ImGui.EndGroup();
                return interactive ? value : 0;
            }
        }
    }
}
