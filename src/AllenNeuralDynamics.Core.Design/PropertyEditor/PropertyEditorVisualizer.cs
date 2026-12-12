using System;
using System.ComponentModel;
using System.Numerics;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Bonsai;
using Newtonsoft.Json;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Specifies when a <see cref="PropertyEditorVisualizer"/> emits the edited object.
    /// </summary>
    public enum PropertyEditMode
    {
        /// <summary>Emit after every change.</summary>
        Immediate,

        /// <summary>Emit when Apply is pressed. For settings that should not change on every keystroke.</summary>
        Apply
    }

    /// <summary>
    /// Holds the object being edited by a property editor: a private copy of the latest input,
    /// so other operators only ever see whole new objects.
    /// </summary>
    /// <typeparam name="T">The type of the edited object.</typeparam>
    public sealed class PropertyEditorState<T> where T : class
    {
        readonly Latest<T> input = new Latest<T>();
        long seenVersion;
        T draft;

        /// <summary>Gets or sets when the edited object is emitted.</summary>
        public PropertyEditMode Mode { get; set; } = PropertyEditMode.Apply;

        /// <summary>Gets the object being edited, or null before the first input.</summary>
        public T Draft => draft;

        /// <summary>Gets whether the draft has edits that were not applied.</summary>
        public bool IsDirty { get; private set; }

        /// <summary>Gets whether a new input arrived while the draft had unapplied edits.</summary>
        public bool InputChanged { get; private set; }

        /// <summary>Receives a new input. May be called from any thread.</summary>
        public void Receive(T value) => input.Set(value);

        /// <summary>Discards edits and copies the latest input.</summary>
        public void Revert()
        {
            draft = Clone(input.Value);
            IsDirty = false;
            InputChanged = false;
        }

        /// <summary>
        /// Draws the editor (on the UI thread). Returns a copy of the edited object when it should
        /// be emitted, or null.
        /// </summary>
        readonly int scopeId = ImGuiWidgets.NewScopeId();

        public T Draw()
        {
            // Own ID scope: several editors can share one window.
            ImGui.PushID(scopeId);
            try { return DrawEditor(); }
            finally { ImGui.PopID(); }
        }

        T DrawEditor()
        {
            var version = input.Version;
            if (version != seenVersion)
            {
                seenVersion = version;
                if (IsDirty) InputChanged = true;
                else draft = Clone(input.Value);
            }

            if (draft == null)
            {
                ImGui.TextDisabled("Waiting for a value…");
                return null;
            }

            var emit = false;
            if (Mode == PropertyEditMode.Apply)
            {
                ImGui.BeginDisabled(!IsDirty);
                if (ImGuiWidgets.ColoredButton("Apply", ImGuiWidgets.Primary)) emit = true;
                ImGui.SameLine();
                if (ImGui.Button("Revert")) Revert();
                ImGui.EndDisabled();
                if (InputChanged)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(ImGuiWidgets.Warning, "Input changed; Revert to load it.");
                }
                ImGui.Separator();
            }

            ImGui.BeginChild("##PropertyEditor", Vector2.Zero);
            var changed = PropertyEditor.Draw(draft);
            ImGui.EndChild();

            return changed ? OnEdited() : emit ? Emit() : null;
        }

        /// <summary>Records an edit of the draft, as the widgets do. Returns the copy to emit, or null.</summary>
        internal T OnEdited()
        {
            if (Mode == PropertyEditMode.Immediate) return Emit();
            IsDirty = true;
            return null;
        }

        T Emit()
        {
            IsDirty = false;
            InputChanged = false;
            return Clone(draft);
        }

        internal static T Clone(T value)
        {
            if (value == null) return null;
            var json = JsonConvert.SerializeObject(value);
            return (T)JsonConvert.DeserializeObject(json, value.GetType());
        }
    }

    /// <summary>
    /// Represents an operator that draws an editor for the properties of the latest input on every
    /// frame tick, and emits edited copies.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws an editor for the properties of the latest input on every frame tick, and emits edited copies. Source1 = the frame tick of a Bonsai.ImGui visualizer builder; Source2 = the objects to edit.")]
    public class PropertyEditorVisualizer
    {
        /// <summary>Gets or sets when the edited object is emitted.</summary>
        [Description("When the edited object is emitted: after every change, or when Apply is pressed.")]
        public PropertyEditMode Mode { get; set; } = PropertyEditMode.Apply;

        /// <summary>Gets or sets whether the editor is drawn.</summary>
        [Description("Whether the editor is drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>
        /// Edits the latest value of <paramref name="source"/>, drawing on every notification of <paramref name="frames"/>.
        /// </summary>
        /// <returns>Copies of the edited object.</returns>
        public IObservable<TSource> Process<TTickSource, TSource>(IObservable<TTickSource> frames, IObservable<TSource> source)
            where TSource : class
        {
            return Observable.Create<TSource>(observer =>
            {
                var state = new PropertyEditorState<TSource>();
                var sourceSubscription = source.Subscribe(state.Receive, observer.OnError);
                var framesSubscription = frames.Subscribe(
                    _ =>
                    {
                        ImGuiDpi.Apply();
                        if (!Visible) return;
                        state.Mode = Mode;
                        var edited = state.Draw();
                        if (edited != null) observer.OnNext(edited);
                    },
                    observer.OnError,
                    observer.OnCompleted);
                return new CompositeDisposable(sourceSubscription, framesSubscription);
            });
        }
    }
}
