using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Xunit;

namespace AllenNeuralDynamics.AindManipulator.Tests
{
    public class ManipulatorChannelTests
    {
        [Fact]
        public void PublishesStateBeforeEveryInputHasEmitted()
        {
            var channel = new ManipulatorChannel("Left");
            var position = new Subject<ManipulatorPosition>();
            var commands = new List<ManipulatorCommand>();
            using (new ConnectManipulatorChannel().Process(
                Observable.Return(channel), position, Observable.Never<bool>(), Observable.Never<bool>(),
                Observable.Never<bool>(), Observable.Never<AindManipulatorCalibration>()).Subscribe(commands.Add))
            {
                Assert.NotNull(channel.LatestState);
                Assert.False(channel.LatestState.IsHomed);
                Assert.Equal(4, channel.LatestState.Axes.Count);

                position.OnNext(new ManipulatorPosition { X = 3 });
                Assert.Equal(3, channel.LatestState.Position.X);

                channel.Send(ManipulatorCommand.Home());
                Assert.Equal(ManipulatorCommandKind.Home, Assert.Single(commands).Kind);
            }
        }

        [Fact]
        public void StateListsOnlyConfiguredAxes()
        {
            var calibration = new AindManipulatorCalibration
            {
                AxisConfiguration = new List<AxisConfiguration> { new AxisConfiguration { Axis = Axis.Z }, new AxisConfiguration { Axis = Axis.X } }
            };
            var state = new ManipulatorState(null, false, false, false, calibration);
            Assert.Equal(new[] { Axis.X, Axis.Z }, state.Axes);
            Assert.False(state.TryGetLimits(Axis.Y1, out _, out _));
        }

        [Fact]
        public void CommandsCopyTheirPosition()
        {
            var position = new ManipulatorPosition { X = 1 };
            var command = ManipulatorCommand.MoveTo(position);
            position.X = 2;
            Assert.Equal(1, command.Position.X);
        }
    }
}
