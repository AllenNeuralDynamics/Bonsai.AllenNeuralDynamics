using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Forms;
using Bonsai.Design;
using Bonsai.ImGui;
using Bonsai.ImGui.Design;
using Bonsai.ImPlot;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Provides an abstract base class for type visualizers drawn with Dear ImGui (and ImPlot)
    /// in their own window.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Values are passed to <see cref="Receive"/> on the thread that produced them, as they arrive.
    /// <see cref="Draw"/> runs on the UI thread at <see cref="FrameRate"/>. Implementations must
    /// hand values from one to the other safely, for example with <see cref="Latest{T}"/> or a
    /// lock-protected buffer.
    /// </para>
    /// <para>
    /// Native ImGui errors (for example, unbalanced Begin/End calls) are shown at the bottom of
    /// the window instead of stopping the visualizer.
    /// </para>
    /// </remarks>
    public abstract class ImGuiDialogVisualizer : DialogTypeVisualizer
    {
        ImGuiControl control;
        string lastError;
        int errorCount;

        /// <summary>Gets the number of frames drawn per second.</summary>
        protected virtual double FrameRate => 30;

        /// <summary>Gets whether buffer swaps wait for the monitor refresh.</summary>
        protected virtual bool VSync => false;

        /// <summary>Gets the color theme.</summary>
        protected virtual ImGuiTheme Theme => ImGuiTheme.Dark;

        /// <summary>Gets the initial size of the visualizer window, in 96-DPI pixels.</summary>
        protected virtual System.Drawing.Size DefaultSize => new System.Drawing.Size(640, 420);

        /// <summary>
        /// Returns the extensions to initialize alongside the ImGui context. ImPlot by default.
        /// </summary>
        protected virtual IEnumerable<IExtensionFactory> GetExtensions()
        {
            yield return ImPlotExtension.Factory;
        }

        /// <summary>Receives a value. Called on the thread that produced it.</summary>
        /// <param name="value">The value.</param>
        protected abstract void Receive(object value);

        /// <summary>Draws one frame, inside a window filling the visualizer. Called on the UI thread.</summary>
        protected abstract void Draw();

        /// <inheritdoc/>
        public override void Load(IServiceProvider provider)
        {
            control = new ImGuiControl
            {
                Dock = DockStyle.Fill,
                Size = DefaultSize
            };
            foreach (var extension in GetExtensions())
            {
                control.Extensions.Add(extension);
            }

            control.Configure += (sender, e) =>
            {
                ImGuiHost.SetVSync(control, VSync);
                AindImGuiStyle.Initialize();
            };
            ImGuiHost.ForgetStyleOnDestroy(control);
            control.Render += (sender, e) => DrawFrame();
            control.Error += (sender, e) =>
            {
                lastError = e.Message;
                errorCount++;
            };

            var visualizerService = (IDialogTypeVisualizerService)provider.GetService(typeof(IDialogTypeVisualizerService));
            visualizerService?.AddControl(control);
        }

        void DrawFrame()
        {
            var viewport = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(viewport.WorkPos);
            ImGui.SetNextWindowSize(viewport.WorkSize);
            const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus |
                ImGuiWindowFlags.NoDocking;
            ImGui.Begin("##" + GetType().Name, flags);
            AindImGuiStyle.Apply(Theme);
            Draw();
            if (errorCount > 0)
            {
                ImGui.Separator();
                ImGui.TextColored(ImGuiWidgets.Warning, $"ImGui errors: {errorCount}. Last: {lastError}");
            }
            ImGui.End();
        }

        /// <inheritdoc/>
        public override void Show(object value)
        {
            Receive(value);
        }

        /// <inheritdoc/>
        public override IObservable<object> Visualize(IObservable<IObservable<object>> source, IServiceProvider provider)
        {
            return Observable.Using(
                () => new Timer(),
                timer =>
                {
                    timer.Interval = Math.Max(1, (int)Math.Round(1000.0 / FrameRate));
                    var redraw = Observable.FromEventPattern<EventHandler, EventArgs>(
                        handler => timer.Tick += handler,
                        handler => timer.Tick -= handler)
                        .Do(_ => control?.Invalidate())
                        .IgnoreElements()
                        .Select(_ => default(object));
                    timer.Start();
                    var values = source.SelectMany(sequence => sequence.Do(Receive));
                    return values.Merge(redraw).Finally(timer.Stop);
                });
        }

        /// <inheritdoc/>
        public override void Unload()
        {
            if (control != null)
            {
                control.Dispose();
                control = null;
            }
        }
    }
}
