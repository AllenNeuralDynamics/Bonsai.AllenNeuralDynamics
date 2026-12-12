using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Draws a <see cref="SoftwareEventLog"/>: a toolbar (search, name filter, pause, clear),
    /// a table of events, and the content of the selected event.
    /// </summary>
    /// <remarks>Call <see cref="Draw"/> on the UI thread, once per frame.</remarks>
    public sealed class SoftwareEventLogView
    {
        const int MaxFilterLength = 256;
        static readonly int[] CapacityOptions = { 100, 500, 1000, 5000, 20000 };

        readonly SoftwareEventLog log;
        readonly SoftwareEventFilter filter = new SoftwareEventFilter();
        List<SoftwareEventEntry> rows = new List<SoftwareEventEntry>();
        SoftwareEventEntry selected;
        string filterText = string.Empty;
        bool paused;
        bool autoScroll = true;

        /// <summary>Initializes a view of <paramref name="log"/>.</summary>
        public SoftwareEventLogView(SoftwareEventLog log)
        {
            this.log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Gets the filter applied to the table.</summary>
        public SoftwareEventFilter Filter => filter;

        /// <summary>Gets or sets whether the table is frozen. Events are still recorded while paused.</summary>
        public bool Paused
        {
            get => paused;
            set => paused = value;
        }

        /// <summary>Gets the selected event, or null.</summary>
        public SoftwareEventEntry Selected => selected;

        /// <summary>Selects an event, as a click on its row does.</summary>
        internal void Select(SoftwareEventEntry entry) => selected = entry;

        /// <summary>Gets the rows shown in the last frame.</summary>
        public IReadOnlyList<SoftwareEventEntry> Rows => rows;

        /// <summary>Draws the view filling the available region.</summary>
        readonly int scopeId = ImGuiWidgets.NewScopeId();

        public void Draw()
        {
            // Own ID scope: several logs can share one window.
            ImGui.PushID(scopeId);
            try { DrawView(); }
            finally { ImGui.PopID(); }
        }

        void DrawView()
        {
            if (!paused) rows = log.Snapshot(filter);

            DrawToolbar();
            var available = ImGui.GetContentRegionAvail();
            var detailHeight = selected != null ? Math.Max(ImGuiDpi.Px(90f), available.Y * 0.35f) : 0f;
            var spacing = ImGui.GetStyle().ItemSpacing.Y;
            var tableHeight = Math.Max(ImGuiDpi.Px(60f), available.Y - detailHeight - (selected != null ? spacing : 0f));
            DrawTable(new Vector2(0, tableHeight));
            if (selected != null) DrawDetail();
        }

        void DrawToolbar()
        {
            ImGui.SetNextItemWidth(ImGuiDpi.Px(200f));
            if (ImGui.InputTextWithHint("##SoftwareEventSearch", "Search names (a, b, ...)", ref filterText, new UIntPtr(MaxFilterLength)))
            {
                filter.Text = filterText;
            }
            ImGuiWidgets.Tooltip("Comma-separated terms; an event matches when its name contains any of them.");

            ImGui.SameLine();
            var searchData = filter.SearchData;
            if (ImGui.Checkbox("Data", ref searchData)) filter.SearchData = searchData;
            ImGuiWidgets.Tooltip("Also search the event data.");

            ImGui.SameLine();
            var hidden = filter.HiddenNames.Count;
            if (ImGui.Button(hidden > 0 ? $"Names ({hidden} hidden)" : "Names")) ImGui.OpenPopup("##SoftwareEventNames");
            DrawNamesPopup();

            ImGui.SameLine();
            if (ImGuiWidgets.Pill(paused ? "Paused" : "Live", paused ? ImGuiWidgets.Warning : ImGuiWidgets.Good, paused))
            {
                paused = !paused;
            }
            ImGuiWidgets.Tooltip("Freeze the table. Events are still recorded.");

            ImGui.SameLine();
            if (ImGui.Button("Clear"))
            {
                log.Clear();
                rows.Clear();
                selected = null;
            }

            ImGui.SameLine();
            ImGui.Checkbox("Follow", ref autoScroll);
            ImGuiWidgets.Tooltip("Scroll to the newest event.");

            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGuiDpi.Px(80f));
            var capacity = log.Capacity;
            if (ImGui.BeginCombo("##SoftwareEventCapacity", capacity.ToString(CultureInfo.InvariantCulture)))
            {
                foreach (var option in CapacityOptions)
                {
                    if (ImGui.Selectable(option.ToString(CultureInfo.InvariantCulture), option == capacity))
                    {
                        log.Capacity = option;
                    }
                }
                ImGui.EndCombo();
            }
            ImGuiWidgets.Tooltip("Number of events kept.");

            ImGui.SameLine();
            ImGui.TextColored(ImGuiWidgets.Muted, $"{rows.Count} shown / {log.TotalCount} received");
        }

        void DrawNamesPopup()
        {
            if (!ImGui.BeginPopup("##SoftwareEventNames")) return;
            var stats = log.NameStats();
            if (ImGui.SmallButton("All")) filter.HiddenNames.Clear();
            ImGui.SameLine();
            if (ImGui.SmallButton("None"))
            {
                foreach (var stat in stats) filter.HiddenNames.Add(stat.Name);
            }
            ImGui.Separator();
            if (stats.Count == 0) ImGui.TextDisabled("No events yet.");
            foreach (var stat in stats)
            {
                var visible = !filter.HiddenNames.Contains(stat.Name);
                var label = (stat.Name.Length > 0 ? stat.Name : "(no name)") + "##name_" + stat.Name;
                if (ImGui.Checkbox(label, ref visible))
                {
                    if (visible) filter.HiddenNames.Remove(stat.Name);
                    else filter.HiddenNames.Add(stat.Name);
                }
                ImGui.SameLine();
                ImGui.TextColored(ImGuiWidgets.Muted, stat.Count.ToString(CultureInfo.InvariantCulture));
            }
            ImGui.EndPopup();
        }

        unsafe void DrawTable(Vector2 size)
        {
            const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.Resizable |
                ImGuiTableFlags.SizingFixedFit;
            if (!ImGui.BeginTable("##SoftwareEvents", 5, flags, size)) return;

            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, ImGuiDpi.FitWidth("000000", 40f));
            ImGui.TableSetupColumn("Timestamp", ImGuiTableColumnFlags.WidthFixed, ImGuiDpi.FitWidth("000000.000000", 80f));
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, ImGuiDpi.Px(160f));
            ImGui.TableSetupColumn("Frame", ImGuiTableColumnFlags.WidthFixed, ImGuiDpi.FitWidth("0000000", 50f));
            ImGui.TableSetupColumn("Data", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();

            var clipper = ImGui.ImGuiListClipper();
            ImGui.Begin(clipper, rows.Count);
            while (ImGui.Step(clipper))
            {
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    DrawRow(rows[i]);
                }
            }
            ImGui.End(clipper);
            ImGui.Destroy(clipper);

            if (autoScroll && !paused && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - ImGui.GetTextLineHeightWithSpacing() * 2)
            {
                ImGui.SetScrollHereY(1f);
            }
            ImGui.EndTable();
        }

        void DrawRow(SoftwareEventEntry entry)
        {
            var value = entry.Event;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var label = entry.Sequence.ToString(CultureInfo.InvariantCulture) + "##row";
            if (ImGui.Selectable(label, ReferenceEquals(entry, selected), ImGuiSelectableFlags.SpanAllColumns))
            {
                selected = ReferenceEquals(entry, selected) ? null : entry;
            }
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(FormatNumber(value.Timestamp));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(value.FrameIndex.HasValue ? value.FrameIndex.Value.ToString(CultureInfo.InvariantCulture) : string.Empty);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.DataPreview);
        }

        void DrawDetail()
        {
            var entry = selected;
            var value = entry.Event;
            ImGui.BeginChild("##SoftwareEventDetail", Vector2.Zero, ImGuiChildFlags.Borders);
            ImGuiWidgets.SectionHeader(entry.Name.Length > 0 ? entry.Name : "(no name)");
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy")) ImGui.SetClipboardText(entry.DataDetail);
            ImGuiWidgets.Tooltip("Copy the data as JSON.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Close")) selected = null;

            ImGui.TextColored(ImGuiWidgets.Muted, "Timestamp");
            ImGui.SameLine();
            ImGui.TextUnformatted($"{FormatNumber(value.Timestamp)} ({value.TimestampSource})");
            if (value.FrameIndex.HasValue || value.FrameTimestamp.HasValue)
            {
                ImGui.TextColored(ImGuiWidgets.Muted, "Frame");
                ImGui.SameLine();
                ImGui.TextUnformatted($"{value.FrameIndex} at {FormatNumber(value.FrameTimestamp)}");
            }
            ImGui.TextColored(ImGuiWidgets.Muted, "Data type");
            ImGui.SameLine();
            ImGui.TextUnformatted(string.IsNullOrEmpty(value.DataTypeHint) ? value.DataType.ToString() : $"{value.DataType} ({value.DataTypeHint})");
            ImGui.Separator();
            ImGui.TextUnformatted(entry.DataDetail);
            ImGui.EndChild();
        }

        static string FormatNumber(double? value)
        {
            return value.HasValue ? value.Value.ToString("F6", CultureInfo.InvariantCulture) : string.Empty;
        }
    }
}
