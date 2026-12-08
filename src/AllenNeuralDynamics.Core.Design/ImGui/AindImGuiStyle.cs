using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;
using ImPlot = Hexa.NET.ImPlot.ImPlot;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Specifies the color theme of AIND ImGui visualizers.
    /// </summary>
    public enum ImGuiTheme
    {
        /// <summary>Dark background, light text.</summary>
        Dark,

        /// <summary>Light background, dark text (the Bonsai.ImGui default).</summary>
        Light
    }

    /// <summary>
    /// Applies the shared look of AIND ImGui visualizers: compact rounded sizes, Segoe UI,
    /// the color theme, and the monitor DPI scale.
    /// </summary>
    /// <remarks>
    /// Call <see cref="Apply"/> at the start of every frame, before drawing. Sizes and the font are
    /// set once per ImGui context; colors are set every frame because the Bonsai.ImGui host resets
    /// them to its light theme at the start of each frame.
    /// </remarks>
    public static class AindImGuiStyle
    {
        /// <summary>The font size, in pixels at 96 DPI.</summary>
        public const float FontSize = 13f;

        static readonly string FontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");
        static readonly HashSet<IntPtr> styledContexts = new HashSet<IntPtr>();
        static readonly Dictionary<IntPtr, int> paintedFrames = new Dictionary<IntPtr, int>();

        /// <summary>Background of the dark theme.</summary>
        public static readonly Vector4 DarkBackground = Rgb(0x24, 0x26, 0x2b);

        /// <summary>
        /// Applies the style, DPI scale and colors to the current ImGui context.
        /// </summary>
        /// <param name="theme">The color theme.</param>
        public static void Apply(ImGuiTheme theme = ImGuiTheme.Dark)
        {
            Initialize();
            ImGuiDpi.Apply();
            if (theme == ImGuiTheme.Dark)
            {
                ApplyDarkColors();
                PaintBackground(DarkBackground);
            }
            else
            {
                ImGui.StyleColorsLight();
                if (!ImPlot.GetCurrentContext().IsNull) ImPlot.StyleColorsLight();
            }
        }

        /// <summary>
        /// Sets the sizes and font of the current context, once per context. <see cref="Apply"/>
        /// calls it; call it directly to load the font before the first frame.
        /// </summary>
        public static unsafe void Initialize()
        {
            var context = (IntPtr)ImGui.GetCurrentContext().Handle;
            lock (styledContexts)
            {
                if (!styledContexts.Add(context)) return;
            }

            // Recoverable errors (for example, an unbalanced Push/Pop) are logged instead of asserting.
            ImGui.GetIO().Handle->ConfigErrorRecoveryEnableAssert = 0;
            SetSizes();
            LoadFont();
        }

        /// <summary>
        /// Forgets that a context was styled. Call when the context is destroyed, so a new
        /// context at the same address is styled again.
        /// </summary>
        internal static void Forget(IntPtr context)
        {
            lock (styledContexts) styledContexts.Remove(context);
            lock (paintedFrames) paintedFrames.Remove(context);
        }

        static unsafe void SetSizes()
        {
            var style = ImGui.GetStyle().Handle;
            style->WindowPadding = new Vector2(8f, 8f);
            style->FramePadding = new Vector2(6f, 3f);
            style->ItemSpacing = new Vector2(6f, 5f);
            style->ItemInnerSpacing = new Vector2(4f, 4f);
            style->CellPadding = new Vector2(6f, 3f);
            style->ScrollbarSize = 12f;
            style->GrabMinSize = 10f;
            style->FrameRounding = 3f;
            style->GrabRounding = 3f;
            style->PopupRounding = 3f;
            style->TabRounding = 3f;
            style->ChildRounding = 4f;
            style->WindowMenuButtonPosition = ImGuiDir.None;
            style->WindowBorderSize = 0f;
        }

        static unsafe void LoadFont()
        {
            if (!File.Exists(FontPath)) return;
            var fonts = new ImFontAtlasPtr(ImGui.GetIO().Handle->Fonts);
            var font = fonts.AddFontFromFileTTF(FontPath, FontSize);
            if (font != null) ImGui.GetIO().Handle->FontDefault = font;
        }

        // The host window background is drawn with the host colors before any visualizer runs;
        // cover it once per frame and context.
        static unsafe void PaintBackground(Vector4 color)
        {
            var context = (IntPtr)ImGui.GetCurrentContext().Handle;
            var frame = ImGui.GetFrameCount();
            lock (paintedFrames)
            {
                if (paintedFrames.TryGetValue(context, out var painted) && painted == frame) return;
                paintedFrames[context] = frame;
            }

            var pos = ImGui.GetWindowPos();
            ImGui.GetWindowDrawList().AddRectFilled(pos, pos + ImGui.GetWindowSize(), ImGui.ColorConvertFloat4ToU32(color));
        }

        static unsafe void ApplyDarkColors()
        {
            ImGui.StyleColorsDark();
            if (!ImPlot.GetCurrentContext().IsNull) ImPlot.StyleColorsDark();
            var style = ImGui.GetStyle().Handle;
            var colors = &style->Colors_0;
            colors[(int)ImGuiCol.WindowBg] = DarkBackground;
            colors[(int)ImGuiCol.ChildBg] = new Vector4(0f, 0f, 0f, 0f);
            colors[(int)ImGuiCol.PopupBg] = Rgb(0x1f, 0x20, 0x24);
            colors[(int)ImGuiCol.Border] = Rgb(0x33, 0x35, 0x3b);
            colors[(int)ImGuiCol.FrameBg] = Rgb(0x1c, 0x1d, 0x21);
            colors[(int)ImGuiCol.FrameBgHovered] = Rgb(0x2a, 0x2c, 0x31);
            colors[(int)ImGuiCol.FrameBgActive] = Rgb(0x30, 0x33, 0x39);
            colors[(int)ImGuiCol.Button] = Rgb(0x3a, 0x3d, 0x44);
            colors[(int)ImGuiCol.ButtonHovered] = Rgb(0x48, 0x4c, 0x55);
            colors[(int)ImGuiCol.ButtonActive] = Rgb(0x2f, 0x6f, 0xde);
            colors[(int)ImGuiCol.CheckMark] = Rgb(0x6c, 0xa0, 0xff);
            colors[(int)ImGuiCol.Header] = Rgb(0x30, 0x33, 0x39);
            colors[(int)ImGuiCol.HeaderHovered] = Rgb(0x3a, 0x3d, 0x44);
            colors[(int)ImGuiCol.HeaderActive] = Rgb(0x2f, 0x6f, 0xde);
            colors[(int)ImGuiCol.Tab] = Rgb(0x2a, 0x2c, 0x31);
            colors[(int)ImGuiCol.TabHovered] = Rgb(0x3a, 0x3d, 0x44);
            colors[(int)ImGuiCol.TabSelected] = Rgb(0x3a, 0x3d, 0x44);
            colors[(int)ImGuiCol.TabSelectedOverline] = Rgb(0x6c, 0xa0, 0xff);
            colors[(int)ImGuiCol.TabDimmed] = Rgb(0x2a, 0x2c, 0x31);
            colors[(int)ImGuiCol.TabDimmedSelected] = Rgb(0x30, 0x33, 0x39);
            colors[(int)ImGuiCol.TableHeaderBg] = Rgb(0x1c, 0x1d, 0x21);
            colors[(int)ImGuiCol.TableRowBg] = new Vector4(0f, 0f, 0f, 0f);
            colors[(int)ImGuiCol.TableRowBgAlt] = new Vector4(1f, 1f, 1f, 0.025f);
            colors[(int)ImGuiCol.TableBorderLight] = Rgb(0x33, 0x35, 0x3b);
            colors[(int)ImGuiCol.Separator] = Rgb(0x33, 0x35, 0x3b);
            colors[(int)ImGuiCol.Text] = Rgb(0xe8, 0xea, 0xed);
            colors[(int)ImGuiCol.TextDisabled] = Rgb(0x9a, 0xa0, 0xa6);
        }

        /// <summary>Converts 8-bit RGB components to an opaque ImGui color.</summary>
        public static Vector4 Rgb(int r, int g, int b)
        {
            return new Vector4(r / 255f, g / 255f, b / 255f, 1f);
        }
    }
}
