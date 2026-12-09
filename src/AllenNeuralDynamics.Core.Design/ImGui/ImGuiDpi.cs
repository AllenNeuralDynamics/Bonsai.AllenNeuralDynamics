using System;
using System.Collections.Generic;
using Hexa.NET.ImGui;
using System.Runtime.InteropServices;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Scales the current ImGui context to the DPI of the monitor showing it. Sizes in AIND
    /// visualizers are written for 96 DPI and converted with <see cref="Px"/>.
    /// </summary>
    public static class ImGuiDpi
    {
        const float BaseDpi = 96f;
        const float MinScale = 0.25f;

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        /// <summary>Gets the scale currently applied to the context (1 at 96 DPI).</summary>
        public static unsafe float Scale => Math.Max(MinScale, ImGui.GetStyle().Handle->FontScaleDpi);

        /// <summary>
        /// Scales the style sizes and fonts of the current context to the monitor DPI. Does
        /// nothing when the scale has not changed, so it is cheap to call every frame.
        /// </summary>
        public static void Apply()
        {
            Apply(Query() * contentScale);
        }

        // Scale of the content being drawn, from PushScale; 1 outside any scope.
        [ThreadStatic] static float contentScaleValue;
        [ThreadStatic] static Stack<KeyValuePair<float, ImGuiStyle>> savedStyles;

        static float contentScale => contentScaleValue > 0 ? contentScaleValue : 1f;

        /// <summary>
        /// Scales everything drawn until <see cref="PopScale"/> (sizes, spacing and fonts) by
        /// <paramref name="factor"/>, on top of the DPI scale. Calls to <see cref="Apply()"/> inside
        /// keep the factor. The style is restored exactly by <see cref="PopScale"/>.
        /// </summary>
        public static unsafe void PushScale(float factor)
        {
            factor = Math.Max(MinScale, factor);
            var style = ImGui.GetStyle();
            if (savedStyles == null) savedStyles = new Stack<KeyValuePair<float, ImGuiStyle>>();
            savedStyles.Push(new KeyValuePair<float, ImGuiStyle>(contentScale, *style.Handle));
            contentScaleValue = contentScale * factor;
            style.ScaleAllSizes(factor);
            style.Handle->FontScaleDpi = Math.Max(MinScale, style.Handle->FontScaleDpi * factor);
        }

        /// <summary>Ends the scope of the last <see cref="PushScale"/>.</summary>
        public static unsafe void PopScale()
        {
            if (savedStyles == null || savedStyles.Count == 0) return;
            var saved = savedStyles.Pop();
            contentScaleValue = saved.Key;
            *ImGui.GetStyle().Handle = saved.Value;
        }

        /// <summary>Scales the style sizes and fonts of the current context to <paramref name="scale"/>.</summary>
        public static unsafe void Apply(float scale)
        {
            scale = Math.Max(MinScale, scale);
            var style = ImGui.GetStyle();
            var current = Math.Max(MinScale, style.Handle->FontScaleDpi);
            if (Math.Abs(scale - current) < 0.01f) return;
            style.ScaleAllSizes(scale / current);
            style.Handle->FontScaleDpi = scale;
        }

        /// <summary>Converts a size in 96-DPI pixels to pixels on the current monitor.</summary>
        public static float Px(float logicalPixels) => logicalPixels * Scale;

        /// <summary>
        /// Returns the width of a button showing <paramref name="text"/>, or <paramref name="minLogicalWidth"/>
        /// (in 96-DPI pixels) if that is wider.
        /// </summary>
        public static unsafe float FitWidth(string text, float minLogicalWidth)
        {
            var padding = ImGui.GetStyle().Handle->FramePadding.X;
            return Math.Max(Px(minLogicalWidth), ImGui.CalcTextSize(text).X + 2f * padding);
        }

        /// <summary>Returns the DPI scale of the window hosting the current context.</summary>
        public static unsafe float Query()
        {
            uint dpi = 0;
            try
            {
                var hwnd = (IntPtr)ImGui.GetMainViewport().Handle->PlatformHandleRaw;
                dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : GetDpiForSystem();
            }
            catch (EntryPointNotFoundException)
            {
                // Windows versions before 10 (1607) have no per-window DPI.
            }
            return dpi > 0 ? dpi / BaseDpi : 1f;
        }
    }
}
