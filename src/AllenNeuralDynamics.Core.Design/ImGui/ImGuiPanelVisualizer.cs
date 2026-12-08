using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Bonsai;
using Bonsai.Design;
using Bonsai.Expressions;
using Bonsai.ImGui;
using Bonsai.ImGui.Design;
using Bonsai.ImPlot;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Displays an <see cref="ImGuiPanelBuilder"/> panel, drawing at its frame rate and with its
    /// vertical sync setting.
    /// </summary>
    public class ImGuiPanelVisualizer : ImGuiMashupVisualizer
    {
        ImGuiPanelBuilder builder;

        /// <inheritdoc/>
        protected override int TargetInterval => builder?.FrameInterval ?? base.TargetInterval;

        /// <inheritdoc/>
        protected override IEnumerable<IExtensionFactory> GetExtensions()
        {
            yield return ImPlotExtension.Factory;
        }

        /// <inheritdoc/>
        public override void Load(IServiceProvider provider)
        {
            var context = (ITypeVisualizerContext)provider.GetService(typeof(ITypeVisualizerContext));
            builder = ExpressionBuilder.GetVisualizerElement(context.Source).Builder as ImGuiPanelBuilder;
            var isNested = provider.GetService(typeof(MashupVisualizer)) is ImGuiMashupVisualizer;
            base.Load(provider);
            if (isNested || builder == null) return;

            // The base class keeps its control internal; find it in the visualizer window.
            var host = provider.GetService(typeof(IDialogTypeVisualizerService)) as Control;
            var control = ImGuiHost.FindControl(host);
            if (control != null)
            {
                var vsync = builder.VSync;
                control.Configure += (sender, e) => ImGuiHost.SetVSync(control, vsync);
                ImGuiHost.ForgetStyleOnDestroy(control);
            }
        }
    }
}
