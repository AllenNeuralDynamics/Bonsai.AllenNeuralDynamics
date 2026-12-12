using System;
using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Draws ImGui widgets that edit the public properties of an object in place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Supported: integers, floating point numbers, bool, enums (combo box), strings, their
    /// nullable forms, and nested objects (tree nodes). Lists are shown read-only, with their count.
    /// </para>
    /// <para>
    /// Honors <see cref="BrowsableAttribute"/>, <see cref="ReadOnlyAttribute"/>,
    /// <see cref="DescriptionAttribute"/> (tooltip), <see cref="CategoryAttribute"/> (grouping),
    /// <see cref="DisplayNameAttribute"/>, and <see cref="Bonsai.RangeAttribute"/> (slider bounds).
    /// The member list is built once per type.
    /// </para>
    /// </remarks>
    public static class PropertyEditor
    {
        const int MaxStringLength = 1024;
        const int MaxDepth = 8;
        static readonly ConcurrentDictionary<Type, EditableProperty[]> propertiesByType = new ConcurrentDictionary<Type, EditableProperty[]>();

        /// <summary>
        /// Draws editors for the properties of <paramref name="target"/>. Returns true when any value changed.
        /// </summary>
        public static bool Draw(object target)
        {
            if (target == null)
            {
                ImGui.TextDisabled("No value");
                return false;
            }
            return DrawObject(target, 0);
        }

        internal static EditableProperty[] GetProperties(Type type)
        {
            return propertiesByType.GetOrAdd(type, t => t
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .Select(p => new EditableProperty(p))
                .Where(p => p.Browsable)
                .OrderBy(p => p.Category, StringComparer.Ordinal)
                .ToArray());
        }

        static bool DrawObject(object target, int depth)
        {
            var changed = false;
            string category = null;
            var categoryOpen = true;
            var properties = GetProperties(target.GetType());
            var hasCategories = properties.Any(p => p.Category.Length > 0);
            foreach (var property in properties)
            {
                if (hasCategories && property.Category != category)
                {
                    category = property.Category;
                    var title = category.Length > 0 ? category : "General";
                    categoryOpen = ImGui.CollapsingHeader(title + "##category" + depth, ImGuiTreeNodeFlags.DefaultOpen);
                }
                if (!categoryOpen) continue;

                ImGui.PushID(property.Name);
                changed |= DrawProperty(target, property, depth);
                ImGui.PopID();
            }
            return changed;
        }

        static bool DrawProperty(object target, EditableProperty property, int depth)
        {
            object value;
            try
            {
                value = property.Info.GetValue(target);
            }
            catch (Exception)
            {
                ImGui.TextDisabled(property.DisplayName + ": <error>");
                return false;
            }

            var type = property.ValueType;
            if (property.IsNested)
            {
                if (value == null || depth >= MaxDepth)
                {
                    ImGui.TextDisabled(property.DisplayName + ": " + (value == null ? "null" : "…"));
                    ImGuiWidgets.Tooltip(property.Description);
                    return false;
                }
                var open = ImGui.TreeNodeEx(property.DisplayName, ImGuiTreeNodeFlags.SpanAvailWidth);
                ImGuiWidgets.Tooltip(property.Description);
                if (!open) return false;
                var nestedChanged = DrawObject(value, depth + 1);
                ImGui.TreePop();
                return nestedChanged;
            }

            if (property.ReadOnly || typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string))
            {
                ImGui.BeginDisabled();
                ImGui.LabelText(property.DisplayName, FormatReadOnly(value));
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip(property.Description);
                return false;
            }

            var changed = DrawValue(property, ref value);
            ImGuiWidgets.Tooltip(property.Description);
            if (changed)
            {
                property.Info.SetValue(target, value);
            }
            return changed;
        }

        static string FormatReadOnly(object value)
        {
            if (value == null) return "null";
            if (value is ICollection collection && !(value is string)) return $"{collection.Count} items";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        static bool DrawValue(EditableProperty property, ref object value)
        {
            var label = property.DisplayName;
            var type = property.ValueType;
            if (property.IsNullable)
            {
                var hasValue = value != null;
                if (ImGui.Checkbox("##hasValue", ref hasValue))
                {
                    value = hasValue ? Activator.CreateInstance(type) : null;
                    return true;
                }
                ImGuiWidgets.Tooltip("Has a value");
                ImGui.SameLine();
                if (!hasValue)
                {
                    ImGui.TextDisabled(label + ": null");
                    return false;
                }
            }

            if (type == typeof(bool))
            {
                var v = (bool)value;
                if (!ImGui.Checkbox(label, ref v)) return false;
                value = v;
                return true;
            }
            if (type == typeof(string))
            {
                var v = (string)value ?? string.Empty;
                if (!ImGui.InputText(label, ref v, new UIntPtr(MaxStringLength))) return false;
                value = v;
                return true;
            }
            if (type.IsEnum) return DrawEnum(label, type, ref value);
            if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
            {
                var v = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                bool changed;
                if (property.Range != null)
                {
                    var f = (float)v;
                    changed = ImGui.SliderFloat(label, ref f, (float)property.Range.Minimum, (float)property.Range.Maximum);
                    v = f;
                }
                else
                {
                    changed = ImGui.InputDouble(label, ref v);
                }
                if (!changed) return false;
                value = Convert.ChangeType(v, type, CultureInfo.InvariantCulture);
                return true;
            }
            if (IsInteger(type))
            {
                var v = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                var i = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, v));
                var changed = property.Range != null
                    ? ImGui.SliderInt(label, ref i, (int)property.Range.Minimum, (int)property.Range.Maximum)
                    : ImGui.InputInt(label, ref i);
                if (!changed) return false;
                value = Convert.ChangeType(Clamp(i, type), type, CultureInfo.InvariantCulture);
                return true;
            }

            ImGui.LabelText(label, FormatReadOnly(value));
            return false;
        }

        static bool DrawEnum(string label, Type type, ref object value)
        {
            var changed = false;
            if (ImGui.BeginCombo(label, value?.ToString() ?? string.Empty))
            {
                foreach (var option in Enum.GetValues(type))
                {
                    if (ImGui.Selectable(option.ToString(), Equals(option, value)))
                    {
                        changed = !Equals(option, value);
                        value = option;
                    }
                }
                ImGui.EndCombo();
            }
            return changed;
        }

        static bool IsInteger(Type type)
        {
            return type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) ||
                type == typeof(uint) || type == typeof(ushort) || type == typeof(sbyte) || type == typeof(ulong);
        }

        static long Clamp(int value, Type type)
        {
            if (type == typeof(byte)) return Math.Max(byte.MinValue, Math.Min(byte.MaxValue, value));
            if (type == typeof(sbyte)) return Math.Max(sbyte.MinValue, Math.Min(sbyte.MaxValue, value));
            if (type == typeof(short)) return Math.Max(short.MinValue, Math.Min(short.MaxValue, value));
            if (type == typeof(ushort)) return Math.Max(ushort.MinValue, Math.Min(ushort.MaxValue, value));
            if (type == typeof(uint) || type == typeof(ulong)) return Math.Max(0, value);
            return value;
        }

        internal sealed class EditableProperty
        {
            public EditableProperty(PropertyInfo info)
            {
                Info = info;
                Name = info.Name;
                var underlying = Nullable.GetUnderlyingType(info.PropertyType);
                IsNullable = underlying != null;
                ValueType = underlying ?? info.PropertyType;
                Browsable = info.GetCustomAttribute<BrowsableAttribute>()?.Browsable ?? true;
                DisplayName = info.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? info.Name;
                Description = info.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
                Category = info.GetCustomAttribute<CategoryAttribute>()?.Category ?? string.Empty;
                Range = info.GetCustomAttribute<Bonsai.RangeAttribute>();
                IsNested = !ValueType.IsPrimitive && !ValueType.IsEnum && ValueType != typeof(string) &&
                    ValueType != typeof(decimal) && ValueType.IsClass && !typeof(IEnumerable).IsAssignableFrom(ValueType);
                ReadOnly = !IsNested && (!info.CanWrite || info.SetMethod == null || !info.SetMethod.IsPublic ||
                    (info.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly ?? false));
            }

            public PropertyInfo Info { get; }
            public string Name { get; }
            public Type ValueType { get; }
            public bool IsNullable { get; }
            public bool IsNested { get; }
            public bool Browsable { get; }
            public bool ReadOnly { get; }
            public string DisplayName { get; }
            public string Description { get; }
            public string Category { get; }
            public Bonsai.RangeAttribute Range { get; }
        }
    }
}
