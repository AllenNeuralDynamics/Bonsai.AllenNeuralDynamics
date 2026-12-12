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
    /// Represents an operator that draws the manipulator controls on every frame tick: position
    /// with per-axis step buttons, an X/Z joystick and Y1/Y2 throttles, Home, Go to initial
    /// position, Move to and Stop.
    /// </summary>
    /// <remarks>
    /// Motion controls start locked until the axes are homed. Unlocking before homing asks for
    /// confirmation. Stop always works. Releasing the joystick or a throttle stops the motion;
    /// so does closing the visualizer.
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws the manipulator controls on every frame tick and sends the commands to the channel. Source1 = the frame tick of a Bonsai.ImGui visualizer builder; Source2 = the ManipulatorChannel. Emits every command sent.")]
    public class AindManipulatorVisualizer
    {
        /// <summary>Gets or sets the name shown in the title bar. Empty to use the channel name.</summary>
        [Description("The name of the manipulator, shown in the title bar. Empty to use the channel name.")]
        public string Name { get; set; }

        /// <summary>
        /// Gets or sets how the position and jog cards are arranged. Auto puts them side by side
        /// when there is room (620 px at 96 DPI) and stacks them otherwise.
        /// </summary>
        [Description("How the position and jog cards are arranged. Auto puts them side by side when there is room and stacks them otherwise.")]
        public ManipulatorLayout Layout { get; set; }

        /// <summary>
        /// Gets or sets where the jog controls are drawn. Inline draws them in the panel; Floating hides
        /// them behind a Jog button in the header that opens them in a floating window.
        /// </summary>
        [Description("Where the jog controls are drawn. Inline: in the panel. Floating: behind a Jog button in the header, in a floating window, so the panel stays compact.")]
        public JogPanelMode JogPanel { get; set; }

        /// <summary>Gets or sets whether the header shows the name, as a large title.</summary>
        [Description("Whether the header shows the name as a large title. Turn off when a tab or card already names it.")]
        public bool ShowTitle { get; set; } = true;

        /// <summary>Gets or sets whether the controls are drawn.</summary>
        [Description("Whether the controls are drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets the speed of the joystick and throttles at full deflection, in mm/s.</summary>
        [Category("Jog")]
        [Description("The speed of the joystick and throttles at full deflection, in mm/s.")]
        public double MaxSpeed { get; set; } = 0.5;

        /// <summary>Gets or sets the distance of one step button press, in mm.</summary>
        [Category("Jog")]
        [Description("The distance of one step button press, in mm.")]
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
                        foreach (var command in panel.Draw(target, Visible))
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
            static readonly double[] SpeedOptions = { 0.1, 0.5, 2 };
            static readonly string[] SpeedLabels = { "0.1", "0.5", "2" };
            static readonly double[] StepOptions = { 0.01, 0.1, 1 };
            static readonly string[] StepLabels = { "0.01", "0.1", "1" };
            static readonly string[] LinkLabels = { "Linked", "Independent" };
            static readonly Vector4 ValueColor = new Vector4(0.93f, 0.94f, 0.96f, 1f);
            static readonly Vector4 Faded = new Vector4(0.60f, 0.63f, 0.66f, 0.45f);
            static readonly Axis[] AllAxes = { Axis.X, Axis.Y1, Axis.Y2, Axis.Z };

            readonly AindManipulatorVisualizer settings;
            readonly ManipulatorControl control = new ManipulatorControl();
            readonly Stopwatch clock = Stopwatch.StartNew();
            readonly List<ManipulatorCommand> commands = new List<ManipulatorCommand>();
            ManipulatorPosition moveTarget = new ManipulatorPosition();
            Vector2 stick;
            float throttle1;
            float throttle2;
            bool yoked = true;
            bool jogOpen;
            bool jogWindowPlaced;
            Vector2 jogAnchor;
            double lastFrame;

            readonly int id = ImGuiWidgets.NewScopeId();

            public ManipulatorPanel(AindManipulatorVisualizer settings)
            {
                this.settings = settings;
            }

            internal ManipulatorControl Control => control;

            internal bool Yoked
            {
                get => yoked;
                set => yoked = value;
            }

            internal bool JogOpen
            {
                get => jogOpen;
                set => jogOpen = value;
            }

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
                if (visible)
                {
                    // Each panel has its own ID scope, so several manipulators in one window never conflict.
                    ImGui.PushID(id);
                    try { DrawPanel(channel, state); }
                    finally { ImGui.PopID(); }
                }
                if (!visible || !control.CanMove(state)) ResetControls();
                // A closed jog window draws no controls, so nothing may keep a deflection.
                if (settings.JogPanel == JogPanelMode.Floating && !jogOpen) ResetControls();

                var deflection = new ManipulatorPosition
                {
                    X = stick.X,
                    Z = stick.Y,
                    Y1 = throttle1,
                    Y2 = yoked && state != null && state.IsEnabled(Axis.Y1) ? throttle1 : throttle2
                };
                // Disabled axes never move (the jog controller ignores them too).
                foreach (var axis in AllAxes)
                {
                    if (state == null || !state.IsEnabled(axis)) deflection[axis] = 0;
                }
                var motion = new List<ManipulatorCommand>();
                control.Update(state, deflection, elapsed, motion);
                commands.InsertRange(0, motion);
                return new List<ManipulatorCommand>(commands);
            }

            void ResetControls()
            {
                stick = Vector2.Zero;
                throttle1 = throttle2 = 0;
            }

            void DrawPanel(ManipulatorChannel channel, ManipulatorState state)
            {
                var name = !string.IsNullOrEmpty(settings.Name) ? settings.Name : channel?.Name;
                DrawHeader(string.IsNullOrEmpty(name) ? "Manipulator" : name, state);
                ImGui.Spacing();
                if (state == null)
                {
                    ImGuiWidgets.BeginCard("##waiting", null);
                    ImGui.TextDisabled(channel == null ? "Waiting for the manipulator channel…" : "Waiting for the manipulator…");
                    ImGuiWidgets.EndCard();
                    return;
                }

                var canMove = control.CanMove(state);
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var available = ImGui.GetContentRegionAvail().X;

                if (settings.JogPanel == JogPanelMode.Floating)
                {
                    // Compact: position and actions only; the jog controls live in their own window.
                    DrawPositionCard(state, canMove, 0f);
                    ImGui.Spacing();
                    DrawActionGrid(state, canMove, available);
                    DrawJogWindow(state, canMove);
                    return;
                }

                var sideBySide = settings.Layout == ManipulatorLayout.Horizontal
                    || (settings.Layout == ManipulatorLayout.Auto && available >= ImGuiDpi.Px(620f));
                var positionWidth = sideBySide ? (float)Math.Floor((available - spacing) * 0.5f) : 0f;

                if (sideBySide)
                {
                    // Side by side: the actions go in a 2x2 grid under the position card,
                    // in the space the taller jog card leaves free.
                    ImGui.BeginGroup();
                    DrawPositionCard(state, canMove, positionWidth);
                    ImGui.Spacing();
                    DrawActionGrid(state, canMove, positionWidth);
                    ImGui.EndGroup();
                    ImGui.SameLine();
                    DrawJogCard(state, canMove, available - positionWidth - spacing);
                    return;
                }

                DrawPositionCard(state, canMove, 0f);
                DrawJogCard(state, canMove, 0f);
                ImGui.Spacing();
                DrawActions(state, canMove);
            }

            void DrawHeader(string name, ManipulatorState state)
            {
                var rowWidth = ImGui.GetContentRegionAvail().X;
                var titleY = ImGui.GetCursorPosY();
                var titleSize = Vector2.Zero;
                if (settings.ShowTitle)
                {
                    ImGui.PushFont(ImGui.GetFont(), AindImGuiStyle.FontSize * 1.6f);
                    ImGui.TextUnformatted(name);
                    titleSize = ImGui.GetItemRectSize();
                    ImGui.PopFont();
                }
                var titleHeight = titleSize.Y;

                // Fixed-width chips, right-aligned, vertically centred on the title.
                var dot = ImGuiDpi.Px(22f);
                var homedWidth = ImGuiWidgets.FitWidest("Not homed") + dot;
                var motionWidth = ImGuiWidgets.FitWidest("Homing", "Moving", "Idle") + dot;
                var lockWidth = ImGuiWidgets.FitWidest("Unlocked", "Locked") + dot;
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var floating = settings.JogPanel == JogPanelMode.Floating;
                var jogWidth = floating ? ImGuiWidgets.FitWidest("Jog ●") + dot : 0f;
                var total = homedWidth + motionWidth + lockWidth + 2 * spacing + (floating ? jogWidth + spacing : 0f);
                if (total > rowWidth)
                {
                    // Narrow panel: the chips shrink so the whole row, Jog included, stays visible.
                    var chips = homedWidth + motionWidth + lockWidth;
                    var factor = Math.Max(0.5f, (chips - (total - rowWidth)) / chips);
                    homedWidth *= factor;
                    motionWidth *= factor;
                    lockWidth *= factor;
                    total = homedWidth + motionWidth + lockWidth + 2 * spacing + (floating ? jogWidth + spacing : 0f);
                }
                if (settings.ShowTitle && titleSize.X + spacing + total <= rowWidth)
                {
                    ImGui.SameLine(Math.Max(0, ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - total));
                    ImGui.SetCursorPosY(titleY + (titleHeight - ImGui.GetFrameHeight()) / 2);
                }
                // Too narrow for both: the chips go under the title instead of over it.

                if (state == null)
                {
                    ImGui.Dummy(new Vector2(total, ImGui.GetFrameHeight()));
                    return;
                }

                ImGuiWidgets.StatusChip("##homed", state.IsHomed ? "Homed" : "Not homed", state.IsHomed ? ImGuiWidgets.Good : ImGuiWidgets.Warning, homedWidth);
                ImGui.SameLine();
                var motion = state.IsHoming ? "Homing" : state.IsMoving ? "Moving" : "Idle";
                ImGuiWidgets.StatusChip("##motion", motion, state.IsHoming || state.IsMoving ? ImGuiWidgets.Primary : ImGuiWidgets.Muted, motionWidth);
                ImGui.SameLine();
                var locked = control.IsLocked(state);
                if (ImGuiWidgets.StatusChip("##lock", locked ? "Locked" : "Unlocked", locked ? ImGuiWidgets.Warning : ImGuiWidgets.Good, lockWidth))
                {
                    if (!locked) control.Lock();
                    else if (!control.Unlock(state, confirmed: false)) ImGui.OpenPopup(UnlockPopup);
                }
                ImGuiWidgets.Tooltip(locked ? "Click to unlock the motion controls." : "Click to lock the motion controls.");
                DrawUnlockPopup(state);
                if (floating) DrawJogToggle(state, jogWidth);
            }

            void DrawUnlockPopup(ManipulatorState state)
            {
                CenterNextPopup();
                if (!ImGui.BeginPopupModal(UnlockPopup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove)) return;
                ImGui.TextUnformatted("The manipulator is not homed.");
                ImGui.TextColored(ImGuiWidgets.Muted, "Positions may be wrong and limits are not known.");
                ImGui.Spacing();
                var width = ImGuiWidgets.FitWidest("Unlock anyway");
                if (ImGuiWidgets.ColoredButton("Unlock anyway", ImGuiWidgets.Danger, new Vector2(width, 0)))
                {
                    control.Unlock(state, confirmed: true);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            void DrawPositionCard(ManipulatorState state, bool canMove, float width)
            {
                ImGuiWidgets.BeginCard("##position", null, width);

                // Title on the left, step size on the right.
                ImGuiWidgets.SectionHeader("Position");
                var segment = ImGuiWidgets.FitWidest("0.01");
                var stepWidth = 3 * segment + 2 * ImGuiDpi.Px(2f);
                var stepLabel = "Step (mm)";
                var labelWidth = ImGui.CalcTextSize(stepLabel).X + ImGui.GetStyle().ItemSpacing.X;
                ImGui.SameLine(Math.Max(0, ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - stepWidth - labelWidth));
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(ImGuiWidgets.Muted, stepLabel);
                ImGui.SameLine();
                var stepIndex = IndexOf(StepOptions, settings.StepSize);
                if (ImGuiWidgets.Segmented("##step", StepLabels, ref stepIndex, segment)) settings.StepSize = StepOptions[stepIndex];
                ImGui.Spacing();

                var buttonSize = ImGui.GetFrameHeight() * 1.15f;
                const ImGuiTableFlags flags = ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX;
                if (ImGui.BeginTable("##axes", 3, flags))
                {
                    ImGui.TableSetupColumn("axis", ImGuiTableColumnFlags.WidthFixed, ImGuiWidgets.FitWidest("Y2"));
                    ImGui.TableSetupColumn("value", ImGuiTableColumnFlags.WidthStretch);
                    ImGui.TableSetupColumn("step", ImGuiTableColumnFlags.WidthFixed, 2 * buttonSize + ImGui.GetStyle().ItemSpacing.X);
                    // Every axis gets a row, so the layout is the same on every rig; axes the
                    // calibration does not configure are shown disabled.
                    foreach (var axis in AllAxes)
                    {
                        var enabled = state.IsEnabled(axis);
                        ImGui.PushID(axis.ToString());
                        ImGui.TableNextRow(ImGuiTableRowFlags.None, buttonSize + ImGuiDpi.Px(10f));
                        ImGui.TableNextColumn();
                        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGuiDpi.Px(4f));
                        ImGui.TextColored(enabled ? ImGuiWidgets.Muted : Faded, axis.ToString());

                        ImGui.TableNextColumn();
                        if (enabled) DrawAxisValue(state, axis, buttonSize);
                        else DrawDisabledAxis(buttonSize);

                        ImGui.TableNextColumn();
                        ImGui.BeginDisabled(!control.CanStep(state, axis, -1));
                        if (ImGui.Button("-##down", new Vector2(buttonSize, buttonSize))) Add(control.Step(state, axis, -1));
                        ImGui.EndDisabled();
                        if (enabled) ImGuiWidgets.Tooltip(StepTooltip(state, axis, -1));
                        ImGui.SameLine();
                        ImGui.BeginDisabled(!control.CanStep(state, axis, +1));
                        if (ImGui.Button("+##up", new Vector2(buttonSize, buttonSize))) Add(control.Step(state, axis, +1));
                        ImGui.EndDisabled();
                        if (enabled) ImGuiWidgets.Tooltip(StepTooltip(state, axis, +1));
                        ImGui.PopID();
                    }
                    ImGui.EndTable();
                }
                ImGuiWidgets.EndCard();
            }

            static void DrawAxisValue(ManipulatorState state, Axis axis, float rowHeight)
            {
                var value = state.Position[axis];
                var hasLimits = state.TryGetLimits(axis, out var min, out var max);
                var outside = !state.IsWithinLimits(axis, value);
                var invalid = state.HasInvalidLimits(axis);
                var origin = ImGui.GetCursorScreenPos();
                var width = ImGui.GetContentRegionAvail().X - ImGuiDpi.Px(8f);
                var draw = ImGui.GetWindowDrawList();

                ImGui.PushFont(ImGui.GetFont(), AindImGuiStyle.FontSize * 1.35f);
                var text = value.ToString("F3", CultureInfo.InvariantCulture);
                var size = ImGui.CalcTextSize(text);
                var unitSize = ImGui.CalcTextSize(" mm");
                var textX = origin.X + width - size.X - unitSize.X;
                draw.AddText(new Vector2(textX, origin.Y), ImGui.ColorConvertFloat4ToU32(outside ? ImGuiWidgets.Warning : ValueColor), text);
                ImGui.PopFont();
                draw.AddText(new Vector2(origin.X + width - ImGui.CalcTextSize("mm").X, origin.Y + size.Y - ImGui.GetTextLineHeight()), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted), "mm");

                var barY = origin.Y + size.Y + ImGuiDpi.Px(4f);
                var start = new Vector2(origin.X, barY);
                var end = new Vector2(origin.X + width, barY);
                if (hasLimits)
                {
                    // Where the axis is between its limits.
                    draw.AddLine(start, end, ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.25f), ImGuiDpi.Px(3f));
                    var fraction = (float)Math.Max(0, Math.Min(1, (value - min) / (max - min)));
                    draw.AddLine(start, new Vector2(origin.X + width * fraction, barY), ImGuiWidgets.WithAlpha(outside ? ImGuiWidgets.Warning : ImGuiWidgets.Primary, 0.9f), ImGuiDpi.Px(3f));
                }
                else
                {
                    // No usable limits: a dashed warning line instead of the bar.
                    var dash = ImGuiDpi.Px(6f);
                    var color = ImGuiWidgets.WithAlpha(invalid ? ImGuiWidgets.Warning : ImGuiWidgets.Muted, invalid ? 0.8f : 0.3f);
                    for (var x = start.X; x < end.X; x += 2 * dash)
                    {
                        draw.AddLine(new Vector2(x, barY), new Vector2(Math.Min(end.X, x + dash), barY), color, ImGuiDpi.Px(2f));
                    }
                }

                ImGui.Dummy(new Vector2(width, rowHeight));
                ImGuiWidgets.Tooltip(LimitsText(state, axis));
            }

            static string LimitsText(ManipulatorState state, Axis axis)
            {
                if (state.TryGetLimits(axis, out var min, out var max))
                {
                    var range = $"Limits: {FormatMm(min)} to {FormatMm(max)} mm";
                    return state.IsWithinLimits(axis, state.Position[axis])
                        ? range
                        : range + Environment.NewLine + "Outside the limits: it can only move back towards them.";
                }
                if (state.HasInvalidLimits(axis))
                {
                    return "The calibration limits are not a valid range (max must be greater than min)." + Environment.NewLine + "The UI does not limit this axis; check the calibration.";
                }
                return "No limits: the calibration is not loaded yet.";
            }

            static void DrawDisabledAxis(float rowHeight)
            {
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGuiDpi.Px(4f));
                ImGui.TextColored(Faded, "Disabled");
                ImGuiWidgets.Tooltip("This axis is not in the calibration (AxisConfiguration), so it is not used.");
                ImGui.Dummy(new Vector2(0, Math.Max(0, rowHeight - ImGui.GetTextLineHeightWithSpacing())));
            }

            string StepTooltip(ManipulatorState state, Axis axis, int direction)
            {
                var sign = direction > 0 ? "+" : "-";
                if (!control.CanMove(state)) return $"Move {axis} by {sign}{FormatNumber(settings.StepSize)} mm (locked)";
                if (!control.CanStep(state, axis, direction)) return $"{axis} is at its {(direction > 0 ? "maximum" : "minimum")} limit.";
                var command = control.Step(state, axis, direction);
                var distance = Math.Abs(command.Position[axis]);
                return distance < settings.StepSize - 1e-9
                    ? $"Move {axis} by {sign}{FormatMm(distance)} mm (stops at the limit)"
                    : $"Move {axis} by {sign}{FormatNumber(settings.StepSize)} mm";
            }

            static string FormatMm(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

            void DrawJogToggle(ManipulatorState state, float width)
            {
                ImGui.SameLine();
                // The dot shows motion while the window is closed, so a running move is never hidden.
                var label = !jogOpen && (state.IsMoving || state.IsHoming) ? "Jog ●##jogtoggle" : "Jog##jogtoggle";
                var clicked = jogOpen
                    ? ImGuiWidgets.ColoredButton(label, ImGuiWidgets.Primary, new Vector2(width, ImGui.GetFrameHeight()))
                    : ImGui.Button(label, new Vector2(width, ImGui.GetFrameHeight()));
                if (clicked)
                {
                    if (jogOpen) CloseJogWindow();
                    else
                    {
                        jogOpen = true;
                        jogAnchor = new Vector2(ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().Y + ImGuiDpi.Px(4f));
                    }
                }
                ImGuiWidgets.Tooltip(jogOpen ? "Close the jog controls (stops any jog)." : "Open the jog controls in a floating window.");
            }

            void CloseJogWindow()
            {
                jogOpen = false;
                ResetControls();
                var stop = control.Release();
                if (stop != null) commands.Add(stop);
            }

            void DrawJogWindow(ManipulatorState state, bool canMove)
            {
                if (!jogOpen) return;
                if (!jogWindowPlaced)
                {
                    // Opens under the Jog button; afterwards it stays where the user moves it.
                    var viewport = ImGui.GetMainViewport();
                    var maxX = viewport.WorkPos.X + viewport.WorkSize.X - ImGuiDpi.Px(380f);
                    ImGui.SetNextWindowPos(new Vector2(Math.Max(viewport.WorkPos.X, Math.Min(jogAnchor.X, maxX)), jogAnchor.Y), ImGuiCond.Always);
                    jogWindowPlaced = true;
                }
                var open = true;
                var flags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking;
                // Window names are global, so the panel scope id keeps several manipulators apart.
                if (ImGui.Begin("Jog##ManipulatorJog" + id, ref open, flags))
                {
                    // A fixed width: an auto-resizing window cannot size a card that fills the window.
                    DrawJogCard(state, canMove, JogCardWidth());
                    ImGui.Spacing();
                    // Stop always works here too.
                    if (ImGuiWidgets.ColoredButton("STOP##jogstop", ImGuiWidgets.Danger, new Vector2(-1, Math.Max(ImGui.GetFrameHeight() * 1.6f, ImGuiDpi.Px(36f)))))
                    {
                        commands.Add(control.Release() ?? ManipulatorCommand.Stop());
                        ResetControls();
                    }
                }
                ImGui.End();
                if (!open) CloseJogWindow();
            }

            static float JogCardWidth()
            {
                // Joystick and two throttles, or the speed row, whichever is wider, plus the card padding.
                var padding = 2 * ImGui.GetStyle().WindowPadding.X;
                var controls = ImGuiDpi.Px(156f) + ImGuiDpi.Px(14f) + 2 * ImGuiDpi.Px(34f) + ImGui.GetStyle().ItemSpacing.X;
                var speedRow = ImGuiWidgets.FitWidest("Speed (mm/s)") + ImGuiWidgets.FitWidest(LinkLabels) * 2 + ImGuiDpi.Px(24f);
                return Math.Max(controls, speedRow) + 2 * padding;
            }

            void DrawJogCard(ManipulatorState state, bool canMove, float width)
            {
                ImGuiWidgets.BeginCard("##jog", "Jog", width);
                var hasX = state.Axes.Contains(Axis.X);
                var hasZ = state.Axes.Contains(Axis.Z);
                var hasY1 = state.Axes.Contains(Axis.Y1);
                var hasY2 = state.Axes.Contains(Axis.Y2);
                var size = ImGuiDpi.Px(156f);

                // Every control is drawn; those of disabled axes stay inert and greyed out.
                ImGui.BeginDisabled(!canMove || !(hasX || hasZ));
                stick = Joystick("##joystick", size, hasX, hasZ, canMove && (hasX || hasZ));
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip(!(hasX || hasZ) ? "X and Z are not in the calibration." : !hasX ? "X is not in the calibration." : !hasZ ? "Z is not in the calibration." : null);
                ImGui.SameLine(0, ImGuiDpi.Px(14f));

                ImGui.BeginDisabled(!canMove || !hasY1);
                throttle1 = Throttle("##y1", "Y1", size, 0, canMove && hasY1);
                ImGui.EndDisabled();
                if (!hasY1) ImGuiWidgets.Tooltip("Y1 is not in the calibration.");
                ImGui.SameLine();

                var linked = yoked && hasY1 && hasY2;
                ImGui.BeginDisabled(!canMove || !hasY2);
                if (linked) Throttle("##y2", "Y2", size, throttle1, false);
                else throttle2 = Throttle("##y2", "Y2", size, 0, canMove && hasY2);
                ImGui.EndDisabled();
                if (!hasY2) ImGuiWidgets.Tooltip("Y2 is not in the calibration.");

                ImGui.Spacing();
                var labelWidth = ImGuiWidgets.FitWidest("Speed (mm/s)");
                {
                    // Always one row, so the card does not change size; only usable with both Y axes.
                    ImGui.BeginDisabled(!(hasY1 && hasY2));
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(ImGuiWidgets.Muted, "Y axes");
                    ImGui.SameLine(labelWidth + ImGui.GetStyle().WindowPadding.X);
                    var link = yoked ? 0 : 1;
                    if (ImGuiWidgets.Segmented("##link", LinkLabels, ref link, ImGuiWidgets.FitWidest(LinkLabels)))
                    {
                        yoked = link == 0;
                        throttle2 = 0;
                    }
                    ImGui.EndDisabled();
                    ImGuiWidgets.Tooltip(hasY1 && hasY2 ? "Linked: Y1 and Y2 move together, keeping their offset." : "Needs both Y1 and Y2 in the calibration.");
                }

                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(ImGuiWidgets.Muted, "Speed (mm/s)");
                ImGui.SameLine(labelWidth + ImGui.GetStyle().WindowPadding.X);
                var speed = IndexOf(SpeedOptions, settings.MaxSpeed);
                if (ImGuiWidgets.Segmented("##speed", SpeedLabels, ref speed, ImGuiWidgets.FitWidest("0.5", "2", "0.1") + ImGuiDpi.Px(8f)))
                {
                    settings.MaxSpeed = SpeedOptions[speed];
                }
                ImGuiWidgets.Tooltip("Speed at full deflection.");

                // Always one line, so the layout does not move when the lock changes.
                ImGui.TextColored(ImGuiWidgets.Muted, canMove
                    ? "Drag to move; release to stop."
                    : state.IsHoming ? "Homing…" : "Locked. Home, or click Locked to unlock.");
                ImGuiWidgets.EndCard();
            }

            void DrawActionGrid(ManipulatorState state, bool canMove, float width)
            {
                var height = Math.Max(ImGui.GetFrameHeight() * 1.6f, ImGuiDpi.Px(36f));
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var size = new Vector2((float)Math.Floor((width - spacing) * 0.5f), height);

                ImGui.BeginDisabled(state.IsHoming);
                if (ImGui.Button("Home", size)) commands.Add(ManipulatorCommand.Home());
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip("Home all axes. Homing unlocks the controls.");
                ImGui.SameLine();
                var initial = state.Calibration?.InitialPosition;
                var initialProblem = InitialPositionProblem(state, initial);
                ImGui.BeginDisabled(!canMove || initialProblem != null);
                if (ImGui.Button("Go to init", size)) commands.Add(ManipulatorCommand.GoToInitialPosition());
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip(initialProblem ?? "Move to the initial position of the calibration: " + FormatPosition(state, initial));

                ImGui.BeginDisabled(!canMove);
                if (ImGui.Button("Move to…", size))
                {
                    moveTarget = ManipulatorCommand.MoveTo(state.Position).Position;
                    ImGui.OpenPopup(MoveToPopup);
                }
                ImGui.EndDisabled();
                DrawMoveToPopup(state);
                // Stop always works, even while locked or homing.
                ImGui.SameLine();
                if (ImGuiWidgets.ColoredButton("STOP", ImGuiWidgets.Danger, size))
                {
                    commands.Add(control.Release() ?? ManipulatorCommand.Stop());
                    ResetControls();
                }
            }

            void DrawActions(ManipulatorState state, bool canMove)
            {
                var height = Math.Max(ImGui.GetFrameHeight() * 1.6f, ImGuiDpi.Px(36f));
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var available = ImGui.GetContentRegionAvail().X;
                var stopWidth = Math.Max(ImGuiDpi.Px(140f), available * 0.25f);
                var buttonWidth = (available - stopWidth - ImGuiDpi.Px(16f) - 2 * spacing) / 3;

                ImGui.BeginDisabled(state.IsHoming);
                if (ImGui.Button("Home", new Vector2(buttonWidth, height))) commands.Add(ManipulatorCommand.Home());
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip("Home all axes. Homing unlocks the controls.");

                ImGui.SameLine();
                var initial = state.Calibration?.InitialPosition;
                var initialProblem = InitialPositionProblem(state, initial);
                ImGui.BeginDisabled(!canMove || initialProblem != null);
                if (ImGui.Button("Go to init", new Vector2(buttonWidth, height))) commands.Add(ManipulatorCommand.GoToInitialPosition());
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip(initialProblem ?? "Move to the initial position of the calibration: " + FormatPosition(state, initial));
                ImGui.SameLine();
                ImGui.BeginDisabled(!canMove);
                if (ImGui.Button("Move to…", new Vector2(buttonWidth, height)))
                {
                    moveTarget = ManipulatorCommand.MoveTo(state.Position).Position;
                    ImGui.OpenPopup(MoveToPopup);
                }
                ImGui.EndDisabled();
                DrawMoveToPopup(state);

                // Stop always works, even while locked or homing.
                ImGui.SameLine(0, spacing + ImGuiDpi.Px(16f));
                if (ImGuiWidgets.ColoredButton("STOP", ImGuiWidgets.Danger, new Vector2(stopWidth, height)))
                {
                    commands.Add(control.Release() ?? ManipulatorCommand.Stop());
                    ResetControls();
                }
            }

            void DrawMoveToPopup(ManipulatorState state)
            {
                CenterNextPopup();
                if (!ImGui.BeginPopupModal(MoveToPopup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove)) return;
                ImGui.TextColored(ImGuiWidgets.Muted, "Target position (mm)");
                ImGui.Spacing();
                var warningWidth = ImGui.CalcTextSize("outside 000.00 to 000.00").X;
                foreach (var axis in state.Axes)
                {
                    var value = moveTarget[axis];
                    ImGui.SetNextItemWidth(ImGuiDpi.Px(140f));
                    if (ImGui.InputDouble(axis.ToString(), ref value, 0.1, 1, "%.3f")) moveTarget[axis] = value;
                    ImGui.SameLine();
                    var outside = state.TryGetLimits(axis, out var min, out var max) && (value < min || value > max);
                    // Reserve the space either way, so the popup does not resize while typing.
                    if (outside) ImGui.TextColored(ImGuiWidgets.Warning, $"outside {min:F2} to {max:F2}");
                    else ImGui.Dummy(new Vector2(warningWidth, ImGui.GetTextLineHeight()));
                }
                ImGui.Spacing();
                var width = ImGuiWidgets.FitWidest("Cancel") + ImGuiDpi.Px(24f);
                // Targets outside the limits are not sent.
                var allWithin = state.Axes.All(axis => state.IsWithinLimits(axis, moveTarget[axis]));
                ImGui.BeginDisabled(!allWithin);
                if (ImGuiWidgets.ColoredButton("Move", ImGuiWidgets.Primary, new Vector2(width, 0)))
                {
                    commands.Add(ManipulatorCommand.MoveTo(moveTarget));
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndDisabled();
                if (!allWithin) ImGuiWidgets.Tooltip("Every target must be within the axis limits.");
                ImGui.SameLine();
                if (ImGui.Button("Cancel", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            static string InitialPositionProblem(ManipulatorState state, ManipulatorPosition initial)
            {
                if (initial is null) return "The calibration has no initial position.";
                var outside = state.Axes.Where(axis => !state.IsWithinLimits(axis, initial[axis])).ToArray();
                if (outside.Length == 0) return null;
                return "The initial position is outside the limits of " + string.Join(", ", outside) + ": " + FormatPosition(state, initial) + ". Check the calibration.";
            }

            static string FormatPosition(ManipulatorState state, ManipulatorPosition position)
            {
                return string.Join(", ", state.Axes.Select(axis => $"{axis} {FormatMm(position[axis])}")) + " mm";
            }

            static void CenterNextPopup()
            {
                var center = ImGui.GetWindowPos() + ImGui.GetWindowSize() * 0.5f;
                ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
            }

            // A round pad. Returns the deflection (x right, y up), from -1 to 1, while dragged; zero otherwise.
            static Vector2 Joystick(string id, float size, bool enableX, bool enableY, bool enabled)
            {
                var origin = ImGui.GetCursorScreenPos();
                ImGui.InvisibleButton(id, new Vector2(size, size));
                var active = enabled && ImGui.IsItemActive();
                var hovered = enabled && ImGui.IsItemHovered();
                var center = origin + new Vector2(size / 2, size / 2);
                var radius = size / 2 - ImGuiDpi.Px(4f);
                var travel = radius - ImGuiDpi.Px(14f);
                var value = Vector2.Zero;
                if (active)
                {
                    var delta = (ImGui.GetIO().MousePos - center) / Math.Max(1f, travel);
                    if (delta.Length() > 1) delta = Vector2.Normalize(delta);
                    value = new Vector2(enableX ? delta.X : 0, enableY ? -delta.Y : 0);
                }

                var draw = ImGui.GetWindowDrawList();
                draw.AddCircleFilled(center, radius, ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.TileColor), 48);
                draw.AddCircle(center, radius, ImGuiWidgets.WithAlpha(hovered || active ? ImGuiWidgets.Primary : ImGuiWidgets.Muted, hovered || active ? 0.6f : 0.25f), 48, ImGuiDpi.Px(1.5f));
                draw.AddCircle(center, travel * 0.5f, ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.12f), 48);
                var guide = ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.18f);
                if (enableY) draw.AddLine(center - new Vector2(0, travel), center + new Vector2(0, travel), guide);
                if (enableX) draw.AddLine(center - new Vector2(travel, 0), center + new Vector2(travel, 0), guide);

                var label = ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted);
                var pad = ImGuiDpi.Px(4f);
                if (enableY)
                {
                    DrawCentered(draw, "+Z", new Vector2(center.X, origin.Y + pad + ImGui.GetTextLineHeight() / 2), label);
                    DrawCentered(draw, "-Z", new Vector2(center.X, origin.Y + size - pad - ImGui.GetTextLineHeight() / 2), label);
                }
                if (enableX)
                {
                    DrawCentered(draw, "-X", new Vector2(origin.X + pad + ImGuiDpi.Px(9f), center.Y), label);
                    DrawCentered(draw, "+X", new Vector2(origin.X + size - pad - ImGuiDpi.Px(9f), center.Y), label);
                }

                var knob = center + new Vector2(value.X, -value.Y) * travel;
                if (active) draw.AddLine(center, knob, ImGuiWidgets.WithAlpha(ImGuiWidgets.Primary, 0.5f), ImGuiDpi.Px(2f));
                draw.AddCircleFilled(knob, ImGuiDpi.Px(13f), ImGui.ColorConvertFloat4ToU32(active ? ImGuiWidgets.Primary : new Vector4(0.36f, 0.38f, 0.42f, 1f)), 32);
                draw.AddCircle(knob, ImGuiDpi.Px(13f), ImGuiWidgets.WithAlpha(new Vector4(1, 1, 1, 1), active ? 0.35f : 0.12f), 32, ImGuiDpi.Px(1f));
                return value;
            }

            // A vertical throttle. Returns the deflection (up positive), from -1 to 1, while dragged; zero otherwise.
            static float Throttle(string id, string label, float height, float shown, bool interactive)
            {
                var width = ImGuiDpi.Px(34f);
                var labelHeight = ImGui.GetTextLineHeight();
                var trackHeight = height - labelHeight - ImGuiDpi.Px(6f);
                ImGui.BeginGroup();
                var origin = ImGui.GetCursorScreenPos();
                ImGui.InvisibleButton(id, new Vector2(width, trackHeight));
                var active = interactive && ImGui.IsItemActive();
                var hovered = interactive && ImGui.IsItemHovered();
                var center = origin.Y + trackHeight / 2;
                var travel = trackHeight / 2 - ImGuiDpi.Px(10f);
                var value = shown;
                if (active) value = Math.Max(-1f, Math.Min(1f, (center - ImGui.GetIO().MousePos.Y) / Math.Max(1f, travel)));
                else if (interactive) value = 0;

                var draw = ImGui.GetWindowDrawList();
                var rounding = width / 2;
                draw.AddRectFilled(origin, origin + new Vector2(width, trackHeight), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.TileColor), rounding);
                draw.AddRect(origin, origin + new Vector2(width, trackHeight), ImGuiWidgets.WithAlpha(hovered || active ? ImGuiWidgets.Primary : ImGuiWidgets.Muted, hovered || active ? 0.6f : 0.25f), rounding, ImDrawFlags.None, ImGuiDpi.Px(1.5f));
                var mid = origin.X + width / 2;
                draw.AddLine(new Vector2(mid - ImGuiDpi.Px(6f), center), new Vector2(mid + ImGuiDpi.Px(6f), center), ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.3f));
                var y = center - value * travel;
                var showing = active || (!interactive && value != 0);
                if (showing) draw.AddLine(new Vector2(mid, center), new Vector2(mid, y), ImGuiWidgets.WithAlpha(ImGuiWidgets.Primary, 0.5f), ImGuiDpi.Px(2f));
                var knobHalf = new Vector2(width / 2 - ImGuiDpi.Px(4f), ImGuiDpi.Px(6f));
                draw.AddRectFilled(new Vector2(mid, y) - knobHalf, new Vector2(mid, y) + knobHalf, ImGui.ColorConvertFloat4ToU32(showing ? ImGuiWidgets.Primary : new Vector4(0.36f, 0.38f, 0.42f, 1f)), ImGuiDpi.Px(4f));

                ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + trackHeight + ImGuiDpi.Px(6f)));
                var labelSize = ImGui.CalcTextSize(label);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - labelSize.X) / 2);
                ImGui.TextColored(ImGuiWidgets.Muted, label);
                ImGui.EndGroup();
                return interactive ? value : 0;
            }

            static void DrawCentered(ImDrawListPtr draw, string text, Vector2 center, uint color)
            {
                var size = ImGui.CalcTextSize(text);
                draw.AddText(center - size / 2, color, text);
            }

            void Add(ManipulatorCommand command)
            {
                if (command != null) commands.Add(command);
            }

            static int IndexOf(double[] options, double value)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    if (Math.Abs(options[i] - value) < 1e-9) return i;
                }
                return -1;
            }

            static string FormatNumber(double value) => value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Specifies where <see cref="AindManipulatorVisualizer"/> draws its jog controls.</summary>
    public enum JogPanelMode
    {
        /// <summary>The jog controls are drawn in the panel.</summary>
        Inline,

        /// <summary>The jog controls open from a Jog button in the header, in a floating window.</summary>
        Floating
    }

    /// <summary>Specifies how the position and jog cards of <see cref="AindManipulatorVisualizer"/> are arranged.</summary>
    public enum ManipulatorLayout
    {
        /// <summary>Side by side when there is room, stacked otherwise.</summary>
        Auto,

        /// <summary>Always side by side.</summary>
        Horizontal,

        /// <summary>Always stacked.</summary>
        Vertical
    }
}
