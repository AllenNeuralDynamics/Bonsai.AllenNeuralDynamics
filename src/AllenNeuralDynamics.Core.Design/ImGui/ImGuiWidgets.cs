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
            ImGui.TextColored(Muted, label);
            ImGui.TextColored(valueColor, value);
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }

        /// <summary>Shows <paramref name="text"/> as a tooltip when the previous item is hovered.</summary>
        public static void Tooltip(string text)
        {
            if (!string.IsNullOrEmpty(text) && ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
            {
                ImGui.SetTooltip(text);
            }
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
