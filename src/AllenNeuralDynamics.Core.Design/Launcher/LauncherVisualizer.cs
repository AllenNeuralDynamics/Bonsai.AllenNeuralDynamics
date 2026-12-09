using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Reactive.Linq;
using Bonsai;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Specifies what a <see cref="LauncherCommand"/> asks for.
    /// </summary>
    public enum LauncherCommandKind
    {
        /// <summary>Start the experiment.</summary>
        StartExperiment,

        /// <summary>End the experiment.</summary>
        EndExperiment,

        /// <summary>A note typed by the experimenter; the text is the note.</summary>
        Annotation,

        /// <summary>The experimenter started despite a warning; the text is the warning.</summary>
        HardwareQA,

        /// <summary>Stop the experiment without ending it. Only sent when <see cref="LauncherVisualizer.ShowStop"/> is set.</summary>
        StopExperiment
    }

    /// <summary>
    /// A button press or a sent note from a <see cref="LauncherVisualizer"/>.
    /// </summary>
    public sealed class LauncherCommand
    {
        /// <summary>Initializes a new command.</summary>
        public LauncherCommand(LauncherCommandKind kind, string text = null)
        {
            Kind = kind;
            Text = text;
        }

        /// <summary>Gets what the command asks for.</summary>
        public LauncherCommandKind Kind { get; }

        /// <summary>Gets the note or the overridden warning, or null.</summary>
        public string Text { get; }

        /// <inheritdoc/>
        public override string ToString() => Text == null ? Kind.ToString() : Kind + ": " + Text;
    }

    /// <summary>
    /// Represents an operator that draws the experiment launcher on every frame tick: a Start/Stop
    /// button, the session details, and a note box. Emits a <see cref="LauncherCommand"/> per press
    /// or sent note.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws the experiment launcher (Start/Stop, session details, notes) on every frame tick. Emits a LauncherCommand per press or sent note; split them with LauncherCommandOfKind. Source1 = the frame tick of a Bonsai.ImGui visualizer builder.")]
    public class LauncherVisualizer
    {
        const int MaxNoteLength = 4096;
        const string WarningPopup = "Start anyway?##LauncherWarning";

        /// <summary>Gets or sets whether the launcher is drawn.</summary>
        [Description("Whether the launcher is drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets whether the experiment is running. Map it from the experiment state.</summary>
        [Description("Whether the experiment is running. Map it from the experiment state.")]
        public bool Running
        {
            get => running;
            set => running = value;
        }

        volatile bool running;

        /// <summary>
        /// Gets or sets a warning that makes Start ask for confirmation (for example, a failed
        /// hardware check). Empty when there is nothing to warn about. Map it with PropertyMapping.
        /// </summary>
        [Description("A warning that makes Start ask for confirmation (for example, a failed hardware check). Empty when there is nothing to warn about. Starting anyway emits a HardwareQA command with the warning.")]
        public string StartWarning { get; set; }

        /// <summary>Gets or sets whether Start can be pressed, for example while the rig is still getting ready.</summary>
        [Description("Whether Start can be pressed, for example while the rig is still getting ready.")]
        public bool StartEnabled { get; set; } = true;

        /// <summary>Gets or sets the text on the Start button, for example a countdown. Empty shows \"Start experiment\".</summary>
        [Description("The text on the Start button, for example a countdown. Empty shows \"Start experiment\".")]
        public string StartText { get; set; }

        /// <summary>
        /// Gets or sets a question that Start asks before starting, for example naming the subject.
        /// Empty starts at once.
        /// </summary>
        [Description("A question that Start asks before starting, for example naming the subject. Empty starts at once.")]
        public string StartConfirmation { get; set; }

        /// <summary>
        /// Gets or sets whether a running experiment shows Stop and End side by side. Stop emits
        /// StopExperiment and End emits EndExperiment. Without it, one Stop button emits EndExperiment.
        /// </summary>
        [Description("Whether a running experiment shows Stop and End side by side. Stop emits StopExperiment and End emits EndExperiment. Without it, one Stop button emits EndExperiment.")]
        public bool ShowStop { get; set; }

        /// <summary>Gets or sets a short state shown above the buttons, for example the task stage.</summary>
        [Description("A short state shown above the buttons, for example the task stage. Empty hides it.")]
        public string Status { get; set; }

        /// <summary>Gets or sets whether the Start/Stop buttons are drawn.</summary>
        [Description("Whether the Start/Stop buttons are drawn. Turn off for a notes-only launcher, for example in another cell.")]
        public bool ShowButtons { get; set; } = true;

        /// <summary>Gets or sets whether the note box is drawn.</summary>
        [Description("Whether the note box is drawn. Turn off for a buttons-only launcher.")]
        public bool ShowNotes { get; set; } = true;

        /// <summary>
        /// Gets or sets the width, in pixels at 96 DPI, of a column left of the buttons that shows
        /// <see cref="Status"/>. The column is always reserved, so the buttons never move. 0 shows
        /// the status above the buttons instead.
        /// </summary>
        [Description("The width, in pixels at 96 DPI, of a column left of the buttons that shows the Status. Always reserved, so the buttons never move. 0 shows the status above the buttons.")]
        public float StatusWidth { get; set; }

        /// <summary>Gets or sets whether the session details are shown.</summary>
        [Category("Session")]
        [Description("Whether the session details are shown. Hide them when another panel shows them.")]
        public bool ShowSession { get; set; } = true;

        /// <summary>Gets or sets the subject name.</summary>
        [Category("Session")]
        [Description("The subject name.")]
        public string Subject { get; set; }

        /// <summary>Gets or sets the session name.</summary>
        [Category("Session")]
        [Description("The session name.")]
        public string SessionName { get; set; }

        /// <summary>Gets or sets the experimenters, comma-separated.</summary>
        [Category("Session")]
        [Description("The experimenters, comma-separated.")]
        public string Experimenter { get; set; }

        /// <summary>Gets or sets the rig name.</summary>
        [Category("Session")]
        [Description("The rig name.")]
        public string RigName { get; set; }

        /// <summary>Gets or sets the folder the session is saved to.</summary>
        [Category("Session")]
        [Description("The folder the session is saved to. Map it once logging starts.")]
        public string DataPath { get; set; }

        /// <summary>Draws the launcher on every notification of <paramref name="frames"/>.</summary>
        /// <returns>The commands from button presses and sent notes.</returns>
        public IObservable<LauncherCommand> Process<TTickSource>(IObservable<TTickSource> frames)
        {
            return Observable.Create<LauncherCommand>(observer =>
            {
                var state = new LauncherState();
                return frames.Subscribe(
                    _ =>
                    {
                        ImGuiDpi.Apply();
                        if (!Visible) return;
                        foreach (var command in state.Draw(this)) observer.OnNext(command);
                    },
                    observer.OnError,
                    observer.OnCompleted);
            });
        }

        internal sealed class LauncherState
        {
            readonly List<KeyValuePair<DateTime, string>> notes = new List<KeyValuePair<DateTime, string>>();
            readonly List<LauncherCommand> pending = new List<LauncherCommand>();
            string note = string.Empty;
            string confirmedWarning;
            bool refocus;
            bool scrollNotes;
            bool started;
            bool stopped;
            bool paused;

            internal bool Started => started;

            internal bool Stopped => stopped;

            internal bool Paused => paused;

            internal IReadOnlyList<KeyValuePair<DateTime, string>> Notes => notes;

            /// <summary>Starts, as the Start button does. Returns false when a warning needs confirmation.</summary>
            internal bool TryStart(string warning)
            {
                if (!string.IsNullOrEmpty(warning)) return false;
                Start(null);
                return true;
            }

            internal void Start(string overriddenWarning)
            {
                started = true;
                if (overriddenWarning != null) pending.Add(new LauncherCommand(LauncherCommandKind.HardwareQA, overriddenWarning));
                pending.Add(new LauncherCommand(LauncherCommandKind.StartExperiment));
            }

            internal void Stop()
            {
                stopped = true;
                pending.Add(new LauncherCommand(LauncherCommandKind.EndExperiment));
            }

            internal void SoftStop()
            {
                paused = true;
                pending.Add(new LauncherCommand(LauncherCommandKind.StopExperiment));
            }

            internal void SendNote(string text)
            {
                if (text == null || text.Trim().Length == 0) return;
                pending.Add(new LauncherCommand(LauncherCommandKind.Annotation, text));
                notes.Add(new KeyValuePair<DateTime, string>(DateTime.Now, text));
                scrollNotes = true;
            }

            internal List<LauncherCommand> TakeCommands()
            {
                var commands = new List<LauncherCommand>(pending);
                pending.Clear();
                return commands;
            }

            readonly int scopeId = ImGuiWidgets.NewScopeId();

            public List<LauncherCommand> Draw(LauncherVisualizer settings)
            {
                // Own ID scope: several launchers can share one window.
                ImGui.PushID(scopeId);
                try { return DrawLauncher(settings); }
                finally { ImGui.PopID(); }
            }

            List<LauncherCommand> DrawLauncher(LauncherVisualizer settings)
            {
                if (settings.StatusWidth > 0f)
                {
                    // The state in a fixed column beside the buttons: one row, and the buttons stay put.
                    var column = ImGuiDpi.Px(settings.StatusWidth);
                    var top = ImGui.GetCursorPosY();
                    ImGui.BeginGroup();
                    ImGui.TextColored(ImGuiWidgets.Muted, "State");
                    ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + column);
                    ImGui.TextUnformatted(string.IsNullOrEmpty(settings.Status) ? "-" : settings.Status);
                    ImGui.PopTextWrapPos();
                    ImGui.EndGroup();
                    ImGui.SameLine(ImGui.GetCursorStartPos().X + column + ImGui.GetStyle().ItemSpacing.X);
                    ImGui.SetCursorPosY(top);
                }
                else if (!string.IsNullOrEmpty(settings.Status))
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, "State");
                    ImGui.SameLine();
                    ImGui.TextUnformatted(settings.Status);
                }

                if (settings.ShowButtons)
                {
                    ImGui.BeginGroup();
                    DrawButtons(settings);
                    ImGui.EndGroup();
                }

                if (settings.ShowSession && ImGui.BeginTable("##LauncherSession", 2, ImGuiTableFlags.SizingStretchProp))
                {
                    Row("Subject", settings.Subject);
                    Row("Session", settings.SessionName);
                    Row("Experimenter", settings.Experimenter);
                    Row("Rig", settings.RigName);
                    Row("Saving to", string.IsNullOrEmpty(settings.DataPath) ? "(created on Start)" : settings.DataPath);
                    ImGui.EndTable();
                }

                if (settings.ShowNotes) DrawNotes();
                return TakeCommands();
            }

            void DrawButtons(LauncherVisualizer settings)
            {
                var available = ImGui.GetContentRegionAvail();
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var height = Math.Max(ImGui.GetFrameHeight() * 1.6f, Math.Min(ImGuiDpi.Px(44f), available.Y * 0.35f));
                if (!settings.Running && !started)
                {
                    var label = string.IsNullOrEmpty(settings.StartText) ? "Start experiment" : settings.StartText;
                    ImGui.BeginDisabled(!settings.StartEnabled);
                    if (ImGuiWidgets.ColoredButton(label + "##LauncherStart", ImGuiWidgets.Primary, new Vector2(available.X, height)))
                    {
                        if (!string.IsNullOrEmpty(settings.StartWarning) || !string.IsNullOrEmpty(settings.StartConfirmation))
                        {
                            confirmedWarning = settings.StartWarning;
                            ImGui.OpenPopup(WarningPopup);
                        }
                        else Start(null);
                    }
                    ImGui.EndDisabled();
                    DrawWarningPopup(settings.StartWarning, settings.StartConfirmation);
                }
                else if (settings.ShowStop)
                {
                    var size = new Vector2((available.X - spacing) / 2f, height);
                    ImGui.BeginDisabled(paused || stopped);
                    if (ImGuiWidgets.ColoredButton((paused ? "Stopped" : "Stop") + "##LauncherSoftStop", ImGuiWidgets.Warning, size))
                    {
                        SoftStop();
                    }
                    ImGui.EndDisabled();
                    ImGui.SameLine();
                    ImGui.BeginDisabled(stopped);
                    if (ImGuiWidgets.ColoredButton((stopped ? "Ending…" : "End experiment") + "##LauncherStop", ImGuiWidgets.Danger, size))
                    {
                        Stop();
                    }
                    ImGui.EndDisabled();
                }
                else
                {
                    ImGui.BeginDisabled(stopped);
                    if (ImGuiWidgets.ColoredButton((stopped ? "Stopping…" : "Stop experiment") + "##LauncherStop", ImGuiWidgets.Danger, new Vector2(available.X, height)))
                    {
                        Stop();
                    }
                    ImGui.EndDisabled();
                }
            }

            void DrawWarningPopup(string currentWarning, string confirmation)
            {
                var center = ImGui.GetWindowPos() + ImGui.GetWindowSize() * 0.5f;
                ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
                if (!ImGui.BeginPopupModal(WarningPopup, ImGuiWindowFlags.AlwaysAutoResize)) return;

                // The warning may clear while the popup is open.
                var warned = !string.IsNullOrEmpty(currentWarning);
                if (warned) ImGui.TextColored(ImGuiWidgets.Bad, currentWarning);
                else if (confirmedWarning != null) ImGui.TextColored(ImGuiWidgets.Good, "The warning cleared.");
                if (!string.IsNullOrEmpty(confirmation)) ImGui.TextUnformatted(confirmation);
                ImGui.Spacing();
                ImGui.TextUnformatted(warned
                    ? "Start the experiment anyway? This is saved as a HardwareQA event."
                    : "Start the experiment?");
                ImGui.Spacing();
                var width = ImGuiDpi.FitWidth("Start anyway", 120f);
                if (ImGuiWidgets.ColoredButton((warned ? "Start anyway" : "Start") + "##LauncherWarningStart", warned ? ImGuiWidgets.Danger : ImGuiWidgets.Primary, new Vector2(width, 0)))
                {
                    Start(warned ? currentWarning : null);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel##LauncherWarningCancel", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape))
                {
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }

            void DrawNotes()
            {
                // The note box and Send on one row, the sent notes under them filling the rest.
                ImGuiWidgets.SectionHeader("Notes");
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var avail = ImGui.GetContentRegionAvail();
                var height = Math.Max(ImGui.GetTextLineHeightWithSpacing() * 3f + ImGui.GetStyle().FramePadding.Y * 2f, avail.Y * 0.4f);
                var sendWidth = ImGuiDpi.FitWidth("Send", 60f);
                var inputWidth = Math.Max(ImGuiDpi.Px(40f), avail.X - sendWidth - spacing);

                if (refocus)
                {
                    ImGui.SetKeyboardFocusHere();
                    refocus = false;
                }
                var send = ImGui.InputTextMultiline("##LauncherNote", ref note, new UIntPtr(MaxNoteLength),
                    new Vector2(inputWidth, height),
                    ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CtrlEnterForNewLine);
                // Multiline boxes have no hint, so draw one over the empty box.
                if (note.Length == 0 && !ImGui.IsItemActive())
                {
                    ImGui.GetWindowDrawList().AddText(
                        ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding,
                        ImGui.GetColorU32(ImGuiCol.TextDisabled),
                        "Enter a note…");
                }
                ImGui.SetItemTooltip("Enter sends the note, Ctrl+Enter adds a new line.");
                ImGui.SameLine();
                send |= ImGui.Button("Send##LauncherSend", new Vector2(sendWidth, height));
                if (send && note.Trim().Length > 0)
                {
                    SendNote(note);
                    note = string.Empty;
                    // An active box keeps showing its own buffer: release it, then focus it again.
                    ImGuiP.ClearActiveID();
                    refocus = true;
                }

                ImGui.BeginChild("##LauncherNotes", new Vector2(0f, Math.Max(ImGui.GetFrameHeight(), ImGui.GetContentRegionAvail().Y)), ImGuiChildFlags.Borders);
                if (notes.Count == 0) ImGui.TextDisabled("Sent notes appear here.");
                foreach (var sent in notes)
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, sent.Key.ToString("HH:mm:ss"));
                    ImGui.SameLine();
                    ImGui.TextWrapped(sent.Value);
                }
                if (scrollNotes)
                {
                    ImGui.SetScrollHereY(1f);
                    scrollNotes = false;
                }
                ImGui.EndChild();
            }

            static void Row(string label, string value)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextColored(ImGuiWidgets.Muted, label);
                ImGui.TableNextColumn();
                ImGui.TextWrapped(string.IsNullOrEmpty(value) ? "-" : value);
            }
        }
    }

    /// <summary>
    /// Represents an operator that keeps only the launcher commands of one kind.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Keeps only the LauncherCommand values of the given kind.")]
    public class LauncherCommandOfKind
    {
        /// <summary>Gets or sets the kind of command to keep.</summary>
        [Description("The kind of command to keep.")]
        public LauncherCommandKind Kind { get; set; }

        /// <summary>Keeps the commands of <see cref="Kind"/>.</summary>
        public IObservable<LauncherCommand> Process(IObservable<LauncherCommand> source)
        {
            return source.Where(command => command.Kind == Kind);
        }
    }
}
