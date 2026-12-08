using System.Linq;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class SoftwareEventLogTests
    {
        static SoftwareEvent Event(string name, double timestamp = 0, object data = null)
        {
            return new SoftwareEvent { Name = name, Timestamp = timestamp, Data = data };
        }

        [Fact]
        public void KeepsNewestEventsInArrivalOrder()
        {
            var log = new SoftwareEventLog(capacity: 3);
            for (int i = 1; i <= 5; i++) log.Add(Event("E", i));

            var rows = log.Snapshot();
            Assert.Equal(new double?[] { 3, 4, 5 }, rows.Select(row => row.Event.Timestamp));
            Assert.Equal(new long[] { 3, 4, 5 }, rows.Select(row => row.Sequence));
            Assert.Equal(5, log.TotalCount);
        }

        [Fact]
        public void ShrinkingCapacityDropsOldest()
        {
            var log = new SoftwareEventLog(capacity: 10);
            for (int i = 1; i <= 6; i++) log.Add(Event("E", i));

            log.Capacity = 2;
            Assert.Equal(new double?[] { 5, 6 }, log.Snapshot().Select(row => row.Event.Timestamp));

            log.Capacity = 4;
            log.Add(Event("E", 7));
            Assert.Equal(new double?[] { 5, 6, 7 }, log.Snapshot().Select(row => row.Event.Timestamp));
        }

        [Fact]
        public void CountsEveryEventPerName()
        {
            var log = new SoftwareEventLog(capacity: 1);
            log.Add(Event("B", 1));
            log.Add(Event("A", 2));
            log.Add(Event("B", 3));
            log.Add(null);

            var stats = log.NameStats();
            Assert.Equal(new[] { "A", "B" }, stats.Select(s => s.Name));
            Assert.Equal(new long[] { 1, 2 }, stats.Select(s => s.Count));
            Assert.Equal(3, stats[1].LastTimestamp);
        }

        [Fact]
        public void ClearRemovesEventsAndCounts()
        {
            var log = new SoftwareEventLog();
            log.Add(Event("A"));
            log.Clear();
            Assert.Empty(log.Snapshot());
            Assert.Empty(log.NameStats());
            Assert.Equal(0, log.TotalCount);
        }

        [Fact]
        public void FilterMatchesAnyTermInNameIgnoringCase()
        {
            var log = new SoftwareEventLog();
            log.Add(Event("GiveReward"));
            log.Add(Event("ChoiceFeedback"));
            log.Add(Event("Lick"));

            var filter = new SoftwareEventFilter { Text = " reward , LICK " };
            Assert.Equal(new[] { "GiveReward", "Lick" }, log.Snapshot(filter).Select(row => row.Name));
        }

        [Fact]
        public void FilterHidesNames()
        {
            var log = new SoftwareEventLog();
            log.Add(Event("A"));
            log.Add(Event("B"));

            var filter = new SoftwareEventFilter();
            filter.HiddenNames.Add("A");
            Assert.Equal(new[] { "B" }, log.Snapshot(filter).Select(row => row.Name));
        }

        [Fact]
        public void FilterSearchesDataOnlyWhenAsked()
        {
            var log = new SoftwareEventLog();
            log.Add(Event("Patch", data: new { Label = "OdorA" }));

            var filter = new SoftwareEventFilter { Text = "odora" };
            Assert.Empty(log.Snapshot(filter));
            filter.SearchData = true;
            Assert.Single(log.Snapshot(filter));
        }

        [Fact]
        public void FormatsDataAsJson()
        {
            var entry = new SoftwareEventLog();
            entry.Add(Event("E", data: new { Value = 1 }));
            var row = entry.Snapshot().Single();
            Assert.Equal("{\"Value\":1}", row.DataPreview);
            Assert.Contains("\"Value\": 1", row.DataDetail);
        }

        [Fact]
        public void ShortensLongPreviews()
        {
            var log = new SoftwareEventLog();
            log.Add(Event("E", data: new string('x', 500)));
            var row = log.Snapshot().Single();
            Assert.True(row.DataPreview.Length < 200);
            Assert.Equal(500, row.DataDetail.Length);
        }
    }
}
