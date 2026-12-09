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
    /// Displays an <see cref="ImGuiPanelBuilder"/> panel, with its vertical sync setting.
    /// The frame rate is the one of the Bonsai.ImGui host.
    /// </summary>
    public class ImGuiPanelVisualizer : ImGuiMashupVisualizer
    {
        ImGuiPanelBuilder builder;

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
            // Containers such as TabControl title their pages with the control name; use the panel name.
            base.Load(builder?.Name != null ? new NamingServiceProvider(provider, builder.Name) : provider);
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

        // Names the control added to the visualizer window or container, so tab pages get a title.
        sealed class NamingServiceProvider : IServiceProvider, IDialogTypeVisualizerService
        {
            readonly IServiceProvider provider;
            readonly IDialogTypeVisualizerService dialog;
            readonly string name;

            public NamingServiceProvider(IServiceProvider provider, string name)
            {
                this.provider = provider;
                this.name = name;
                dialog = (IDialogTypeVisualizerService)provider.GetService(typeof(IDialogTypeVisualizerService));
            }

            public object GetService(Type serviceType)
            {
                if (serviceType == typeof(IDialogTypeVisualizerService) && dialog != null) return this;
                return provider.GetService(serviceType);
            }

            public void AddControl(Control control)
            {
                control.Name = name;
                dialog.AddControl(control);
            }
        }
    }
}
