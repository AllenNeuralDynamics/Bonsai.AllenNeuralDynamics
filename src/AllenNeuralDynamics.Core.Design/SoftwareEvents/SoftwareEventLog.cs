using System;
using System.Collections.Generic;
using System.Linq;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Newtonsoft.Json;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// A software event kept by a <see cref="SoftwareEventLog"/>.
    /// </summary>
    public sealed class SoftwareEventEntry
    {
        const int PreviewLength = 160;
        static readonly JsonSerializerSettings PreviewSettings = new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            Formatting = Formatting.None
        };
        static readonly JsonSerializerSettings DetailSettings = new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            Formatting = Formatting.Indented
        };

        string preview;
        string detail;

        internal SoftwareEventEntry(long sequence, SoftwareEvent value)
        {
            Sequence = sequence;
            Event = value;
        }

        /// <summary>Gets the position of the event in arrival order, starting at 1.</summary>
        public long Sequence { get; }

        /// <summary>Gets the event.</summary>
        public SoftwareEvent Event { get; }

        /// <summary>Gets the event name, or an empty string.</summary>
        public string Name => Event.Name ?? string.Empty;

        /// <summary>Gets the event data on one line, shortened to fit a table cell.</summary>
        public string DataPreview
        {
            get
            {
                if (preview == null)
                {
                    var text = Format(Event.Data, PreviewSettings);
                    preview = text.Length > PreviewLength ? text.Substring(0, PreviewLength) + "…" : text;
                }
                return preview;
            }
        }

        /// <summary>Gets the event data as indented JSON.</summary>
        public string DataDetail => detail ??= Format(Event.Data, DetailSettings);

        static string Format(object data, JsonSerializerSettings settings)
        {
            if (data == null) return string.Empty;
            if (data is string text) return text;
            try
            {
                return JsonConvert.SerializeObject(data, settings);
            }
            catch (Exception)
            {
                return data.ToString();
            }
        }
    }

    /// <summary>
    /// Counts of the events received with one name.
    /// </summary>
    public readonly struct SoftwareEventNameStats
    {
        internal SoftwareEventNameStats(string name, long count, double? lastTimestamp)
        {
            Name = name;
            Count = count;
            LastTimestamp = lastTimestamp;
        }

        /// <summary>Gets the event name.</summary>
        public string Name { get; }

        /// <summary>Gets the number of events received with this name, including ones no longer kept.</summary>
        public long Count { get; }

        /// <summary>Gets the timestamp of the last event with this name.</summary>
        public double? LastTimestamp { get; }
    }

    /// <summary>
    /// Keeps the most recent software events, and counts per event name, for display.
    /// </summary>
    /// <remarks>
    /// <see cref="Add"/> may be called from any thread. <see cref="Snapshot"/> returns copies,
    /// so the caller can draw them without holding a lock.
    /// </remarks>
    public sealed class SoftwareEventLog
    {
        /// <summary>The default number of events kept.</summary>
        public const int DefaultCapacity = 1000;

        readonly object gate = new object();
        readonly Dictionary<string, long> counts = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly Dictionary<string, double?> lastTimestamps = new Dictionary<string, double?>(StringComparer.Ordinal);
        SoftwareEventEntry[] buffer;
        int start;
        int count;
        long sequence;

        /// <summary>Initializes a new log keeping <paramref name="capacity"/> events.</summary>
        public SoftwareEventLog(int capacity = DefaultCapacity)
        {
            buffer = new SoftwareEventEntry[Math.Max(1, capacity)];
        }

        /// <summary>Gets or sets the number of events kept. Shrinking drops the oldest events.</summary>
        public int Capacity
        {
            get { lock (gate) return buffer.Length; }
            set
            {
                lock (gate)
                {
                    value = Math.Max(1, value);
                    if (value == buffer.Length) return;
                    var kept = CopyEntries(Math.Min(count, value));
                    buffer = new SoftwareEventEntry[value];
                    Array.Copy(kept, buffer, kept.Length);
                    start = 0;
                    count = kept.Length;
                }
            }
        }

        /// <summary>Gets the total number of events received since creation or the last clear.</summary>
        public long TotalCount
        {
            get { lock (gate) return sequence; }
        }

        /// <summary>Adds an event. Null events are ignored.</summary>
        public void Add(SoftwareEvent value)
        {
            if (value == null) return;
            lock (gate)
            {
                var entry = new SoftwareEventEntry(++sequence, value);
                var name = entry.Name;
                counts.TryGetValue(name, out var nameCount);
                counts[name] = nameCount + 1;
                lastTimestamps[name] = value.Timestamp;

                var index = (start + count) % buffer.Length;
                buffer[index] = entry;
                if (count < buffer.Length) count++;
                else start = (start + 1) % buffer.Length;
            }
        }

        /// <summary>Removes all events and counts.</summary>
        public void Clear()
        {
            lock (gate)
            {
                Array.Clear(buffer, 0, buffer.Length);
                start = 0;
                count = 0;
                sequence = 0;
                counts.Clear();
                lastTimestamps.Clear();
            }
        }

        /// <summary>Returns the kept events that pass <paramref name="filter"/>, oldest first.</summary>
        public List<SoftwareEventEntry> Snapshot(SoftwareEventFilter filter = null)
        {
            SoftwareEventEntry[] entries;
            lock (gate) entries = CopyEntries(count);
            if (filter == null || filter.IsEmpty) return entries.ToList();
            return entries.Where(filter.Matches).ToList();
        }

        /// <summary>Returns the counts per event name, sorted by name.</summary>
        public List<SoftwareEventNameStats> NameStats()
        {
            lock (gate)
            {
                return counts
                    .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(pair => new SoftwareEventNameStats(pair.Key, pair.Value, lastTimestamps[pair.Key]))
                    .ToList();
            }
        }

        // Copies the newest `length` entries, oldest first. Caller holds the lock.
        SoftwareEventEntry[] CopyEntries(int length)
        {
            var result = new SoftwareEventEntry[length];
            var first = start + (count - length);
            for (int i = 0; i < length; i++)
            {
                result[i] = buffer[(first + i) % buffer.Length];
            }
            return result;
        }
    }

    /// <summary>
    /// Selects software events by name and text.
    /// </summary>
    public sealed class SoftwareEventFilter
    {
        string text = string.Empty;
        string[] terms = Array.Empty<string>();

        /// <summary>Gets the names that are hidden.</summary>
        public HashSet<string> HiddenNames { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets or sets the search text: comma-separated terms. An event matches when any term is
        /// part of its name (or of its data, with <see cref="SearchData"/>), ignoring case.
        /// </summary>
        public string Text
        {
            get => text;
            set
            {
                text = value ?? string.Empty;
                terms = text.Split(',')
                    .Select(term => term.Trim())
                    .Where(term => term.Length > 0)
                    .ToArray();
            }
        }

        /// <summary>Gets or sets whether the search text is also matched against the event data.</summary>
        public bool SearchData { get; set; }

        /// <summary>Gets whether the filter lets every event through.</summary>
        public bool IsEmpty => terms.Length == 0 && HiddenNames.Count == 0;

        /// <summary>Returns whether <paramref name="entry"/> passes the filter.</summary>
        public bool Matches(SoftwareEventEntry entry)
        {
            if (HiddenNames.Contains(entry.Name)) return false;
            if (terms.Length == 0) return true;
            foreach (var term in terms)
            {
                if (Contains(entry.Name, term)) return true;
                if (SearchData && Contains(entry.DataPreview, term)) return true;
            }
            return false;
        }

        static bool Contains(string value, string term)
        {
            return value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
