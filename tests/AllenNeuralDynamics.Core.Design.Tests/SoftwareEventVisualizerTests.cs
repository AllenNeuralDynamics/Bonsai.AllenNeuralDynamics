using System;
using System.Reactive;
using System.Reactive.Subjects;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class SoftwareEventVisualizerTests
    {
        [Fact]
        public void DrawsOnEachTick()
        {
            var ticks = new Subject<Unit>();
            var events = new Subject<SoftwareEvent>();
            var drawn = 0;
            using (var gui = new HeadlessImGui())
            using (new SoftwareEventVisualizer().Process(ticks, events).Subscribe(_ => drawn++))
            {
                events.OnNext(new SoftwareEvent { Name = "A", Data = 1 });
                gui.Frames(3, () => ticks.OnNext(Unit.Default));
                Assert.Equal(3, drawn);
                Assert.Empty(gui.Errors);
            }
        }
    }
}
