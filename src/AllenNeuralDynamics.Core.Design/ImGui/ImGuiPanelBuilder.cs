using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq.Expressions;
using System.Reactive;
using System.Reactive.Linq;
using Bonsai;
using Bonsai.ImGui.Design;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Represents an operator that configures an AIND ImGui panel: a Dear ImGui window, with ImPlot,
    /// whose vertical sync and theme can be set. Emits a notification on every frame;
    /// draw on that notification.
    /// </summary>
    /// <remarks>
    /// Vertical sync only applies to the top-level panel of a visualizer window.
    /// Panels nested inside it (mashups) draw with the top-level panel.
    /// </remarks>
    [TypeVisualizer(typeof(ImGuiPanelVisualizer))]
    [Description("Configures an AIND Dear ImGui panel (with ImPlot) with configurable vertical sync and theme. Emits a notification on every frame.")]
    public class ImGuiPanelBuilder : ImGuiMashupVisualizerBuilder
    {
        /// <summary>
        /// Gets or sets whether buffer swaps wait for the monitor refresh. Off by default: with
        /// vertical sync on, each frame can block the UI thread until the next refresh.
        /// </summary>
        [Category("Performance")]
        [Description("Whether buffer swaps wait for the monitor refresh. Off by default, since it can block the UI thread on every frame.")]
        public bool VSync { get; set; }

        /// <summary>Gets or sets the color theme.</summary>
        [Category("Appearance")]
        [Description("The color theme.")]
        public ImGuiTheme Theme { get; set; } = ImGuiTheme.Dark;

        /// <inheritdoc/>
        public override Expression Build(IEnumerable<Expression> arguments)
        {
            var render = base.Build(arguments);
            return Expression.Call(typeof(ImGuiPanelBuilder), nameof(ApplyStyle), null, render, Expression.Constant(this));
        }

        static IObservable<Unit> ApplyStyle(IObservable<Unit> source, ImGuiPanelBuilder builder)
        {
            return source.Do(_ => AindImGuiStyle.Apply(builder.Theme));
        }
    }
}
