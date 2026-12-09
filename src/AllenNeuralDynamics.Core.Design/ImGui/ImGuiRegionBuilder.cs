using System;
using System.ComponentModel;
using System.Numerics;
using System.Reactive.Linq;
using Bonsai;
using Bonsai.ImGui;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Represents an operator that draws downstream content inside a child region whose height
    /// is a fraction of the window, for laying out panels in rows. Use <c>TableBuilder</c> for columns.
    /// </summary>
    /// <remarks>
    /// Set <see cref="Top"/> on every row: branches of a workflow are not guaranteed to draw in the
    /// order of their edges, so rows that only follow each other can swap. A region with
    /// <see cref="Height"/> 0 fills the rest of the window below its top.
    /// </remarks>
    [WorkflowElementIcon("Bonsai:ElementIcon.Visualizer")]
    [Description("Draws downstream content inside a child region whose height is a fraction of the window. A height of 0 fills the rest.")]
    public class ImGuiRegionBuilder : ControlBuilder
    {
        /// <summary>
        /// Gets or sets the height as a fraction of the window (between 0 and 1). 0 fills the rest of the window.
        /// </summary>
        [Category("Layout")]
        [Range(0, 1)]
        [Editor(DesignTypes.SliderEditor, DesignTypes.UITypeEditor)]
        [Description("The height as a fraction of the window (between 0 and 1). 0 fills the rest of the window.")]
        public float Height { get; set; }

        /// <summary>
        /// Gets or sets where the region starts, as a fraction of the window (between 0 and 1).
        /// A negative value places the region after the previous item.
        /// </summary>
        [Category("Layout")]
        [Description("Where the region starts, as a fraction of the window (between 0 and 1). A negative value places it after the previous item.")]
        public float Top { get; set; } = -1f;

        /// <summary>Gets or sets the minimum height, in pixels at 96 DPI.</summary>
        [Category("Layout")]
        [Description("The minimum height, in pixels at 96 DPI.")]
        public float MinHeight { get; set; } = 40f;

        /// <summary>Gets or sets an optional title drawn at the top of the region.</summary>
        [Category("Appearance")]
        [Description("An optional title drawn at the top of the region.")]
        public string Title { get; set; }

        /// <summary>Gets or sets whether the region is drawn as a card (rounded, shaded background).</summary>
        [Category("Appearance")]
        [Description("Whether the region is drawn as a card (rounded, shaded background).")]
        public bool Card { get; set; } = true;

        /// <inheritdoc/>
        protected override IObservable<TSource> Generate<TSource>(IObservable<TSource> source)
        {
            return Observable.Defer(() =>
            {
                // One ID per subscription, so regions without a name never collide.
                var id = "##" + (Name ?? "Region") + ImGuiWidgets.NewScopeId();
                return Observable.Create<TSource>(observer => source.Subscribe(value =>
                {
                    if (!Visible) return;
                    ImGuiDpi.Apply();
                    if (Begin(id, Top, Height, MinHeight, Title, Card)) observer.OnNext(value);
                    End(Card);
                }, observer.OnError, observer.OnCompleted));
            });
        }

        /// <summary>
        /// Computes the height of a region: <paramref name="fraction"/> of <paramref name="windowHeight"/>
        /// (less the spacing between items), clamped between <paramref name="minHeight"/> and
        /// <paramref name="available"/>. A fraction of 0 or less returns <paramref name="available"/>.
        /// </summary>
        public static float ComputeHeight(float fraction, float windowHeight, float available, float spacing, float minHeight)
        {
            if (fraction <= 0f) return Math.Max(minHeight, available);
            var height = Math.Min(1f, fraction) * windowHeight - spacing;
            return Math.Max(minHeight, Math.Min(height, available));
        }

        internal static unsafe bool Begin(string id, float top, float fraction, float minHeight, string title, bool card)
        {
            var style = ImGui.GetStyle().Handle;
            var windowHeight = ImGui.GetWindowHeight() - 2f * style->WindowPadding.Y;
            if (top >= 0f)
            {
                // Place the region itself, so the layout does not depend on the drawing order.
                ImGui.SetCursorPosY(ImGui.GetCursorStartPos().Y + Math.Min(1f, top) * windowHeight);
            }
            var height = ComputeHeight(fraction, windowHeight, ImGui.GetContentRegionAvail().Y,
                style->ItemSpacing.Y, ImGuiDpi.Px(minHeight));

            var childFlags = ImGuiChildFlags.None;
            if (card)
            {
                ImGui.PushStyleColor(ImGuiCol.ChildBg, ImGuiWidgets.CardColor);
                ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, ImGuiDpi.Px(6f));
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(ImGuiDpi.Px(8f), ImGuiDpi.Px(6f)));
                childFlags |= ImGuiChildFlags.AlwaysUseWindowPadding;
            }

            var visible = ImGui.BeginChild(id, new Vector2(0, height), childFlags,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            if (visible && !string.IsNullOrEmpty(title))
            {
                ImGuiWidgets.SectionHeader(title);
            }
            return visible;
        }

        internal static void End(bool card)
        {
            ImGui.EndChild();
            if (card)
            {
                ImGui.PopStyleVar(2);
                ImGui.PopStyleColor();
            }
        }
    }
}
