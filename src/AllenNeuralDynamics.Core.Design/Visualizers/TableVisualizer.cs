using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Reactive.Linq;
using System.Reflection;
using System.Xml.Serialization;
using Bonsai;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Represents an operator that draws the public properties and fields of an object as a
    /// two-column table on every frame tick.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws the public properties and fields of Item as a two-column table on every frame tick. Map Item with PropertyMapping.")]
    public class TableVisualizer
    {
        static readonly ConcurrentDictionary<Type, MemberInfo[]> membersByType = new ConcurrentDictionary<Type, MemberInfo[]>();

        /// <summary>Gets or sets whether the table is drawn.</summary>
        [Description("Whether the table is drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets the font size, in pixels at 96 DPI.</summary>
        [Description("The font size, in pixels at 96 DPI.")]
        public float FontSize { get; set; } = 16f;

        /// <summary>Gets or sets whether the column header row is hidden.</summary>
        [Description("Whether the column header row is hidden.")]
        public bool HideHeader { get; set; } = true;

        /// <summary>Gets or sets whether members inherited from base types are included.</summary>
        [Description("Whether members inherited from base types are included.")]
        public bool IncludeInherited { get; set; }

        /// <summary>Gets or sets the object to show. Set it with PropertyMapping.</summary>
        [XmlIgnore]
        [Browsable(false)]
        public object Item { get; set; }

        /// <summary>Gets or sets whether the values are drawn as one wrapping row of chips instead of a table.</summary>
        [Description("Whether the values are drawn as one wrapping row of chips (name, then value) instead of a table. Fits a short summary in one line.")]
        public bool Inline { get; set; }

        /// <summary>Draws <see cref="Item"/> on every notification of <paramref name="source"/>.</summary>
        /// <returns>The notifications of <paramref name="source"/>, after drawing.</returns>
        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return Observable.Defer(() =>
            {
                // One ID scope per subscription: several tables can share one window.
                var scopeId = ImGuiWidgets.NewScopeId();
                return source.Do(_ =>
                {
                    ImGuiDpi.Apply();
                    if (!Visible) return;
                    ImGui.PushID(scopeId);
                    // Font sizes are scaled by the DPI factor (style.FontScaleDpi) by ImGui itself.
                    ImGui.PushFont(ImGui.GetFont(), FontSize);
                    if (Inline) DrawInline(Item, IncludeInherited);
                    else Draw(Item, HideHeader, IncludeInherited);
                    ImGui.PopFont();
                    ImGui.PopID();
                });
            });
        }

        internal static MemberInfo[] GetMembers(Type type, bool includeInherited)
        {
            return membersByType.GetOrAdd(type, t =>
                t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.GetIndexParameters().Length == 0 && p.CanRead)
                    .Cast<MemberInfo>()
                    .Concat(t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                    .ToArray())
                .Where(m => includeInherited || m.DeclaringType == type)
                .ToArray();
        }

        static object GetValue(MemberInfo member, object item)
        {
            try
            {
                return member is PropertyInfo property ? property.GetValue(item) : ((FieldInfo)member).GetValue(item);
            }
            catch (Exception)
            {
                return "<error>";
            }
        }

        internal static void DrawInline(object item, bool includeInherited)
        {
            if (item == null)
            {
                ImGui.TextDisabled("No value");
                return;
            }

            var style = ImGui.GetStyle();
            var padding = new Vector2(ImGuiDpi.Px(10f), ImGuiDpi.Px(3f));
            var gap = ImGuiDpi.Px(6f);
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            var first = true;
            foreach (var member in GetMembers(item.GetType(), includeInherited))
            {
                var value = GetValue(member, item);
                var name = member.Name;
                var text = value != null ? value.ToString() : "null";
                var nameSize = ImGui.CalcTextSize(name);
                var size = new Vector2(nameSize.X + ImGuiDpi.Px(6f) + ImGui.CalcTextSize(text).X, nameSize.Y) + padding * 2f;
                // Wrap to the next line when the chip does not fit after the previous one.
                if (!first)
                {
                    ImGui.SameLine(0, gap);
                    if (ImGui.GetCursorScreenPos().X + size.X > right) ImGui.NewLine();
                }
                first = false;
                var min = ImGui.GetCursorScreenPos();
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(min, min + size, ImGuiWidgets.WithAlpha(ImGuiWidgets.TileColor, 1f), size.Y * 0.5f);
                draw.AddText(min + padding, ImGui.GetColorU32(ImGuiWidgets.Muted), name);
                draw.AddText(min + padding + new Vector2(nameSize.X + ImGuiDpi.Px(6f), 0), ImGui.GetColorU32(ImGuiCol.Text), text);
                ImGui.Dummy(size);
            }
        }

        internal static void Draw(object item, bool hideHeader, bool includeInherited)
        {
            if (item == null)
            {
                ImGui.TextDisabled("No value");
                return;
            }

            const ImGuiTableFlags flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
                ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY;
            if (!ImGui.BeginTable("##TableVisualizer", 2, flags, ImGui.GetContentRegionAvail())) return;
            ImGui.TableSetupColumn("Property", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch, 2f);
            if (!hideHeader) ImGui.TableHeadersRow();

            foreach (var member in GetMembers(item.GetType(), includeInherited))
            {
                var value = GetValue(member, item);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextColored(ImGuiWidgets.Muted, member.Name);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(value != null ? value.ToString() : "null");
            }
            ImGui.EndTable();
        }
    }
}
