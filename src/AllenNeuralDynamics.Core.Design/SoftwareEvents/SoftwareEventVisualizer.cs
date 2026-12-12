using System;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Bonsai;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Represents an operator that draws a searchable table of software events, with the content
    /// of the selected event, inside an ImGui panel.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws a searchable table of software events inside an ImGui panel. Source1 = the frame tick of a Bonsai.ImGui visualizer builder (ImGuiVisualizer, ImPlotVisualizer or ImGuiPanel); Source2 = the software events.")]
    public class SoftwareEventVisualizer
    {
        int capacity = SoftwareEventLog.DefaultCapacity;

        /// <summary>Gets or sets the number of events kept.</summary>
        [Description("The number of events kept.")]
        public int Capacity
        {
            get => capacity;
            set => capacity = Math.Max(1, value);
        }

        /// <summary>Gets or sets whether the panel is drawn. Events are recorded either way.</summary>
        [Description("Whether the panel is drawn. Events are recorded either way.")]
        public bool Visible { get; set; } = true;

        /// <summary>
        /// Records <paramref name="events"/> and draws them on every notification of <paramref name="frames"/>.
        /// </summary>
        /// <returns>A notification after each frame is drawn.</returns>
        public IObservable<Unit> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<SoftwareEvent> events)
        {
            return Observable.Create<Unit>(observer =>
            {
                var log = new SoftwareEventLog(Capacity);
                var view = new SoftwareEventLogView(log);
                var eventsSubscription = events.Subscribe(log.Add, observer.OnError);
                var framesSubscription = frames.Subscribe(
                    _ =>
                    {
                        // Theme-neutral: the builder owns the colors, but sizes follow the monitor DPI.
                        ImGuiDpi.Apply();
                        if (Visible) view.Draw();
                        observer.OnNext(Unit.Default);
                    },
                    observer.OnError,
                    observer.OnCompleted);
                return new CompositeDisposable(eventsSubscription, framesSubscription);
            });
        }
    }
}
