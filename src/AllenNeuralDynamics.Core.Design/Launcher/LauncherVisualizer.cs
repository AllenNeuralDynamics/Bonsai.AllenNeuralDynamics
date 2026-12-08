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
        HardwareQA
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
            bool started;
            bool stopped;

            internal bool Started => started;

            internal bool Stopped => stopped;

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

            internal void SendNote(string text)
            {
                if (text == null || text.Trim().Length == 0) return;
                pending.Add(new LauncherCommand(LauncherCommandKind.Annotation, text));
                notes.Insert(0, new KeyValuePair<DateTime, string>(DateTime.Now, text));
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
                var available = ImGui.GetContentRegionAvail();
                var buttonSize = new Vector2(available.X, Math.Max(ImGui.GetFrameHeight() * 1.8f, ImGuiDpi.Px(44f)));
                if (!settings.Running && !started)
                {
                    var warning = settings.StartWarning;
                    if (ImGuiWidgets.ColoredButton("Start experiment##LauncherStart", ImGuiWidgets.Primary, buttonSize) && !TryStart(warning))
                    {
                        confirmedWarning = warning;
                        ImGui.OpenPopup(WarningPopup);
                    }
                    DrawWarningPopup(settings.StartWarning);
                }
                else
                {
                    ImGui.BeginDisabled(stopped);
                    if (ImGuiWidgets.ColoredButton((stopped ? "Stopping…" : "Stop experiment") + "##LauncherStop", ImGuiWidgets.Danger, buttonSize))
                    {
                        Stop();
                    }
                    ImGui.EndDisabled();
                }

                if (ImGui.BeginTable("##LauncherSession", 2, ImGuiTableFlags.SizingStretchProp))
                {
                    Row("Subject", settings.Subject);
                    Row("Session", settings.SessionName);
                    Row("Experimenter", settings.Experimenter);
                    Row("Rig", settings.RigName);
                    Row("Saving to", string.IsNullOrEmpty(settings.DataPath) ? "(created on Start)" : settings.DataPath);
                    ImGui.EndTable();
                }

                ImGui.Separator();
                DrawNotes();
                return TakeCommands();
            }

            void DrawWarningPopup(string currentWarning)
            {
                var center = ImGui.GetWindowPos() + ImGui.GetWindowSize() * 0.5f;
                ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
                if (!ImGui.BeginPopupModal(WarningPopup, ImGuiWindowFlags.AlwaysAutoResize)) return;

                // The warning may clear while the popup is open.
                var resolved = string.IsNullOrEmpty(currentWarning);
                ImGui.TextColored(resolved ? ImGuiWidgets.Good : ImGuiWidgets.Bad, resolved ? "The warning cleared." : currentWarning);
                ImGui.Spacing();
                ImGui.TextUnformatted(resolved
                    ? "Start the experiment?"
                    : "Start the experiment anyway? This is saved as a HardwareQA event.");
                ImGui.Spacing();
                var width = ImGuiDpi.FitWidth("Start anyway", 120f);
                if (ImGuiWidgets.ColoredButton((resolved ? "Start" : "Start anyway") + "##LauncherWarningStart", resolved ? ImGuiWidgets.Primary : ImGuiWidgets.Danger, new Vector2(width, 0)))
                {
                    Start(resolved ? null : currentWarning ?? confirmedWarning);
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
                ImGuiWidgets.SectionHeader("Notes");
                if (refocus)
                {
                    ImGui.SetKeyboardFocusHere();
                    refocus = false;
                }
                var sendWidth = ImGuiDpi.FitWidth("Send", 60f);
                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - sendWidth - ImGui.GetStyle().ItemSpacing.X);
                var send = ImGui.InputTextWithHint("##LauncherNote", "Enter a note…", ref note, new UIntPtr(MaxNoteLength), ImGuiInputTextFlags.EnterReturnsTrue);
                ImGui.SameLine();
                send |= ImGui.Button("Send##LauncherSend", new Vector2(sendWidth, 0));
                if (send && note.Trim().Length > 0)
                {
                    SendNote(note);
                    note = string.Empty;
                    ImGuiP.ClearActiveID();
                    refocus = true;
                }

                ImGui.BeginChild("##LauncherNotes", Vector2.Zero);
                if (notes.Count == 0) ImGui.TextDisabled("Notes are sent as Annotation commands.");
                foreach (var sent in notes)
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, sent.Key.ToString("HH:mm:ss"));
                    ImGui.SameLine();
                    ImGui.TextWrapped(sent.Value);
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
