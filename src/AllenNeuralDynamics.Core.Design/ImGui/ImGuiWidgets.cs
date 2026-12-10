using System;
using System.Numerics;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Colors and small widgets shared by AIND ImGui visualizers.
    /// </summary>
    public static class ImGuiWidgets
    {
        /// <summary>Secondary text.</summary>
        public static readonly Vector4 Muted = new Vector4(0.60f, 0.63f, 0.66f, 1f);

        /// <summary>A healthy or successful state.</summary>
        public static readonly Vector4 Good = new Vector4(0.29f, 0.87f, 0.50f, 1f);

        /// <summary>A failed or dangerous state.</summary>
        public static readonly Vector4 Bad = new Vector4(1.00f, 0.45f, 0.45f, 1f);

        /// <summary>A state that needs attention.</summary>
        public static readonly Vector4 Warning = new Vector4(0.98f, 0.75f, 0.25f, 1f);

        /// <summary>Fill of primary action buttons (start, apply).</summary>
        public static readonly Vector4 Primary = new Vector4(0.18f, 0.44f, 0.87f, 1f);

        /// <summary>Fill of stop and destructive buttons.</summary>
        public static readonly Vector4 Danger = new Vector4(0.76f, 0.25f, 0.29f, 1f);

        /// <summary>Background of value tiles.</summary>
        public static readonly Vector4 TileColor = new Vector4(0.11f, 0.11f, 0.13f, 1f);

        /// <summary>Returns <paramref name="color"/> with a different alpha, packed for draw lists.</summary>
        public static uint WithAlpha(Vector4 color, float alpha)
        {
            return ImGui.ColorConvertFloat4ToU32(new Vector4(color.X, color.Y, color.Z, alpha));
        }

        /// <summary>Draws a small, upper-case section title.</summary>
        public static void SectionHeader(string text)
        {
            ImGui.TextColored(Muted, text.ToUpperInvariant());
        }

        /// <summary>
        /// Pushes button colors derived from <paramref name="color"/>. Pop with <see cref="PopButtonColor"/>.
        /// </summary>
        public static void PushButtonColor(Vector4 color)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(Math.Min(1f, color.X + 0.08f), Math.Min(1f, color.Y + 0.08f), Math.Min(1f, color.Z + 0.08f), 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(color.X * 0.85f, color.Y * 0.85f, color.Z * 0.85f, 1f));
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 1f, 1f, 1f));
        }

        /// <summary>Pops the colors pushed by <see cref="PushButtonColor"/>.</summary>
        public static void PopButtonColor()
        {
            ImGui.PopStyleColor(4);
        }

        /// <summary>
        /// Draws a square button with the "open in a new window" icon (a box with an arrow leaving its
        /// top-right corner), highlighted while <paramref name="open"/>. Returns true when clicked.
        /// </summary>
        public static bool PopOutButton(string id, bool open)
        {
            // A square with an arrow leaving its top-right corner: the usual "open in a new window" icon.
            var side = ImGui.GetFrameHeight();
            var clicked = open
                ? ColoredButton(id, Primary, new Vector2(side, side))
                : ImGui.Button(id, new Vector2(side, side));
            var min = ImGui.GetItemRectMin();
            var draw = ImGui.GetWindowDrawList();
            var color = ImGui.GetColorU32(ImGuiCol.Text);
            var thickness = Math.Max(1f, ImGuiDpi.Px(1.5f));
            var pad = side * 0.25f;
            var a = min + new Vector2(pad, pad);
            var b = min + new Vector2(side - pad, side - pad);
            var mid = (a + b) / 2;
            // The box, open at the top right where the arrow leaves it.
            draw.AddLine(new Vector2(mid.X, a.Y), a, color, thickness);
            draw.AddLine(a, new Vector2(a.X, b.Y), color, thickness);
            draw.AddLine(new Vector2(a.X, b.Y), b, color, thickness);
            draw.AddLine(b, new Vector2(b.X, mid.Y), color, thickness);
            // The arrow.
            var tip = new Vector2(b.X + pad * 0.35f, a.Y - pad * 0.35f);
            var head = (b.X - a.X) * 0.4f;
            draw.AddLine(mid, tip, color, thickness);
            draw.AddLine(tip, tip - new Vector2(head, 0), color, thickness);
            draw.AddLine(tip, tip + new Vector2(0, head), color, thickness);
            return clicked;
        }

        /// <summary>Draws a filled button. Returns true when clicked.</summary>
        public static bool ColoredButton(string label, Vector4 color, Vector2 size = default)
        {
            PushButtonColor(color);
            var clicked = ImGui.Button(label, size);
            PopButtonColor();
            return clicked;
        }

        /// <summary>Draws a rounded toggle-like button, filled when selected. Returns true when clicked.</summary>
        public static bool Pill(string label, Vector4 color, bool selected)
        {
            var text = selected ? new Vector4(0.07f, 0.07f, 0.08f, 1f) : color;
            var fill = selected ? color : new Vector4(0f, 0f, 0f, 0f);
            ImGui.PushStyleColor(ImGuiCol.Button, fill);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, selected ? color : new Vector4(color.X, color.Y, color.Z, 0.20f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color);
            ImGui.PushStyleColor(ImGuiCol.Text, text);
            ImGui.PushStyleColor(ImGuiCol.Border, color);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ImGuiDpi.Px(12f));
            var clicked = ImGui.Button(label);
            ImGui.PopStyleVar(2);
            ImGui.PopStyleColor(5);
            return clicked;
        }

        /// <summary>Draws a small labelled value tile, like a dashboard stat.</summary>
        public static void Tile(string id, string label, string value, Vector4 valueColor, Vector2 size)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, TileColor);
            ImGui.BeginChild(id, size, ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.NoScrollbar);
            ColoredText(Muted, label);
            ColoredText(valueColor, value);
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }

        /// <summary>
        /// Draws <paramref name="text"/> in <paramref name="color"/> as is. Unlike
        /// <c>ImGui.TextColored</c>, the text is not a printf format, so "%" and other format
        /// characters in values are shown unchanged.
        /// </summary>
        public static void ColoredText(Vector4 color, string text)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(text ?? string.Empty);
            ImGui.PopStyleColor();
        }

        static int nextScopeId;

        /// <summary>
        /// Returns a new ID for <c>ImGui.PushID</c>, unique in the process. A view that pushes
        /// its own ID around its drawing can appear several times in one window without
        /// "conflicting ID" errors (ImGui IDs are only unique within their ID stack).
        /// </summary>
        public static int NewScopeId() => System.Threading.Interlocked.Increment(ref nextScopeId);

        /// <summary>Shows <paramref name="text"/> as a tooltip when the previous item is hovered.</summary>
        public static void Tooltip(string text)
        {
            if (!string.IsNullOrEmpty(text) && ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort | ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip(text);
            }
        }

        /// <summary>Background of cards.</summary>
        public static readonly Vector4 CardColor = new Vector4(0.165f, 0.173f, 0.192f, 1f);

        /// <summary>
        /// Returns the width that fits the widest of <paramref name="labels"/> on a button, so a
        /// control keeps its size when its text changes.
        /// </summary>
        public static float FitWidest(params string[] labels)
        {
            var padding = ImGui.GetStyle().FramePadding.X * 2;
            var widest = 0f;
            foreach (var label in labels) widest = Math.Max(widest, ImGui.CalcTextSize(label).X);
            return widest + padding;
        }

        /// <summary>
        /// Draws a status chip: a colored dot and a label, at a fixed width so changing the label
        /// does not move what follows. Returns true when clicked.
        /// </summary>
        public static bool StatusChip(string id, string label, Vector4 color, float width)
        {
            var height = ImGui.GetFrameHeight();
            var origin = ImGui.GetCursorScreenPos();
            var clicked = ImGui.InvisibleButton(id, new Vector2(width, height));
            var hovered = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();
            var rounding = height / 2;
            draw.AddRectFilled(origin, origin + new Vector2(width, height), WithAlpha(color, hovered ? 0.24f : 0.14f), rounding);
            var dot = origin + new Vector2(rounding, height / 2);
            draw.AddCircleFilled(dot, ImGuiDpi.Px(3.5f), ImGui.ColorConvertFloat4ToU32(color));
            var textSize = ImGui.CalcTextSize(label);
            var textX = origin.X + rounding + ImGuiDpi.Px(8f);
            draw.AddText(new Vector2(textX, origin.Y + (height - textSize.Y) / 2), ImGui.ColorConvertFloat4ToU32(color), label);
            return clicked;
        }

        /// <summary>
        /// Draws a segmented control: equal-width options, the selected one filled. Returns true
        /// when the selection changed.
        /// </summary>
        public static bool Segmented(string id, string[] options, ref int selected, float segmentWidth)
        {
            var changed = false;
            ImGui.PushID(id);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGuiDpi.Px(2f), ImGui.GetStyle().ItemSpacing.Y));
            for (int i = 0; i < options.Length; i++)
            {
                if (i > 0) ImGui.SameLine();
                var isSelected = i == selected;
                ImGui.PushStyleColor(ImGuiCol.Button, isSelected ? Primary : TileColor);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, isSelected ? Primary : new Vector4(0.24f, 0.25f, 0.28f, 1f));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, Primary);
                ImGui.PushStyleColor(ImGuiCol.Text, isSelected ? new Vector4(1, 1, 1, 1) : Muted);
                if (ImGui.Button(options[i] + "##" + i, new Vector2(segmentWidth, 0)) && !isSelected)
                {
                    selected = i;
                    changed = true;
                }
                ImGui.PopStyleColor(4);
            }
            ImGui.PopStyleVar();
            ImGui.PopID();
            return changed;
        }

        /// <summary>
        /// Begins a card: a rounded panel with an optional title, sized to its content height.
        /// Always call <see cref="EndCard"/>.
        /// </summary>
        public static void BeginCard(string id, string title, float width = 0)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, CardColor);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, ImGuiDpi.Px(8f));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(ImGuiDpi.Px(12f), ImGuiDpi.Px(10f)));
            ImGui.BeginChild(id, new Vector2(width, 0), ImGuiChildFlags.AlwaysUseWindowPadding | ImGuiChildFlags.AutoResizeY, ImGuiWindowFlags.NoScrollbar);
            if (!string.IsNullOrEmpty(title))
            {
                SectionHeader(title);
                ImGui.Spacing();
            }
        }

        /// <summary>Ends a card started with <see cref="BeginCard"/>.</summary>
        public static void EndCard()
        {
            ImGui.EndChild();
            ImGui.PopStyleVar(2);
            ImGui.PopStyleColor();
        }

        /// <summary>Draws a muted "(?)" marker that shows <paramref name="text"/> when hovered.</summary>
        public static void HelpMarker(string text)
        {
            ImGui.TextDisabled("(?)");
            Tooltip(text);
        }

        /// <summary>
        /// Draws a filled button that asks for confirmation in a modal popup before acting.
        /// Returns true on the frame the user confirms.
        /// </summary>
        /// <param name="label">The button label. Use "##" suffixes to keep IDs unique.</param>
        /// <param name="message">The question shown in the popup.</param>
        /// <param name="color">The button fill.</param>
        /// <param name="size">The button size, or zero to fit the label.</param>
        public static bool ConfirmButton(string label, string message, Vector4 color, Vector2 size = default)
        {
            var popupId = "Confirm##" + label;
            if (ColoredButton(label, color, size))
            {
                ImGui.OpenPopup(popupId);
            }

            var confirmed = false;
            if (ImGui.BeginPopupModal(popupId, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
            {
                ImGui.TextUnformatted(message);
                ImGui.Spacing();
                var width = ImGuiDpi.Px(80f);
                if (ColoredButton("Yes", color, new Vector2(width, 0)))
                {
                    confirmed = true;
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("No", new Vector2(width, 0)) || ImGui.IsKeyPressed(ImGuiKey.Escape))
                {
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }
            return confirmed;
        }
    }
}
