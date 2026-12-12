using System.Collections.Generic;
using Xunit;

namespace AllenNeuralDynamics.AindManipulator.Tests
{
    public class JogControllerTests
    {
        static ManipulatorState State(double x = 0, double y1 = 0, double y2 = 0, double z = 0, double min = -100, double max = 100)
        {
            var calibration = new AindManipulatorCalibration
            {
                AxisConfiguration = new List<AxisConfiguration>
                {
                    new AxisConfiguration { Axis = Axis.X, MinLimit = min, MaxLimit = max },
                    new AxisConfiguration { Axis = Axis.Y1, MinLimit = min, MaxLimit = max },
                    new AxisConfiguration { Axis = Axis.Y2, MinLimit = min, MaxLimit = max },
                    new AxisConfiguration { Axis = Axis.Z, MinLimit = min, MaxLimit = max },
                }
            };
            return new ManipulatorState(new ManipulatorPosition { X = x, Y1 = y1, Y2 = y2, Z = z }, false, true, false, calibration);
        }

        static ManipulatorPosition Speed(double x = 0, double y1 = 0, double y2 = 0, double z = 0)
        {
            return new ManipulatorPosition { X = x, Y1 = y1, Y2 = y2, Z = z };
        }

        [Fact]
        public void SendsMoveToImmediatelyThenAtInterval()
        {
            var jog = new JogController { MaxSpeed = 1, UpdateInterval = 0.05, Lead = 10 };
            var first = jog.Update(State(), Speed(x: 1), 0.02);
            Assert.Equal(ManipulatorCommandKind.MoveTo, first.Kind);
            Assert.Equal(0.02, first.Position.X, 6);

            Assert.Null(jog.Update(State(), Speed(x: 1), 0.02));
            var next = jog.Update(State(), Speed(x: 1), 0.04);
            Assert.Equal(ManipulatorCommandKind.MoveTo, next.Kind);
            Assert.Equal(0.08, next.Position.X, 6);
        }

        [Fact]
        public void OnlyJoggedAxesMove()
        {
            var jog = new JogController { MaxSpeed = 2, Lead = 10 };
            var command = jog.Update(State(x: 1, y1: 2, y2: 3, z: 4), Speed(z: -0.5), 1);
            Assert.Equal(1, command.Position.X);
            Assert.Equal(2, command.Position.Y1);
            Assert.Equal(3, command.Position.Y2);
            Assert.Equal(3, command.Position.Z, 6);
        }

        [Fact]
        public void YokedAxesKeepTheirOffset()
        {
            var jog = new JogController { MaxSpeed = 1, Lead = 10 };
            var command = jog.Update(State(y1: 5, y2: 7), Speed(y1: 1, y2: 1), 0.5);
            Assert.Equal(2, command.Position.Y2 - command.Position.Y1, 6);
        }

        [Fact]
        public void TargetLeadsPositionByAtMostLead()
        {
            var jog = new JogController { MaxSpeed = 1, Lead = 0.3, UpdateInterval = 0.001 };
            ManipulatorCommand command = null;
            // The motor does not move (for example, the UI froze the position updates).
            for (int i = 0; i < 100; i++) command = jog.Update(State(), Speed(x: 1), 0.05) ?? command;
            Assert.Equal(0.3, command.Position.X, 6);
        }

        [Fact]
        public void TargetIsClampedToLimits()
        {
            var jog = new JogController { MaxSpeed = 10, Lead = 10 };
            var command = jog.Update(State(x: 0.5, min: 0, max: 1), Speed(x: 1), 1);
            Assert.Equal(1, command.Position.X);
            command = new JogController { MaxSpeed = 10, Lead = 10 }.Update(State(x: 0.5, min: 0, max: 1), Speed(x: -1), 1);
            Assert.Equal(0, command.Position.X);
        }

        [Fact]
        public void AxisPastALimitIsNotPulledBack()
        {
            // Pushing further out holds the axis where it is; pushing back towards the limits moves it.
            var outward = new JogController { MaxSpeed = 1, Lead = 10 }.Update(State(x: 5, min: 0, max: 1), Speed(x: 1), 1);
            Assert.Equal(5, outward.Position.X);
            var inward = new JogController { MaxSpeed = 1, Lead = 10 }.Update(State(x: 5, min: 0, max: 1), Speed(x: -1), 1);
            Assert.Equal(4, inward.Position.X, 6);
        }

        [Fact]
        public void DisabledAxesDoNotMove()
        {
            var calibration = new AindManipulatorCalibration
            {
                AxisConfiguration = new List<AxisConfiguration> { new AxisConfiguration { Axis = Axis.X, MinLimit = -10, MaxLimit = 10 } }
            };
            var state = new ManipulatorState(new ManipulatorPosition(), false, true, false, calibration);
            var jog = new JogController { MaxSpeed = 1, Lead = 10 };
            Assert.Null(jog.Update(state, Speed(y2: 1), 1));
            var command = jog.Update(state, Speed(x: 1, y2: 1), 1);
            Assert.Equal(1, command.Position.X, 6);
            Assert.Equal(0, command.Position.Y2);
        }

        [Fact]
        public void InvalidLimitsAreReported()
        {
            var state = State(min: 5, max: 5);
            Assert.True(state.HasInvalidLimits(Axis.X));
            Assert.False(state.TryGetLimits(Axis.X, out _, out _));
            Assert.False(State().HasInvalidLimits(Axis.X));
        }

        [Fact]
        public void ReleaseStopsOnce()
        {
            var jog = new JogController();
            Assert.Null(jog.Update(State(), Speed(), 0.1));
            jog.Update(State(), Speed(x: 1), 0.1);
            Assert.True(jog.IsJogging);
            Assert.Equal(ManipulatorCommandKind.Stop, jog.Update(State(), Speed(), 0.1).Kind);
            Assert.False(jog.IsJogging);
            Assert.Null(jog.Release());
        }

        [Fact]
        public void SpeedsAreClampedToFullDeflection()
        {
            var jog = new JogController { MaxSpeed = 1, Lead = 10 };
            Assert.Equal(1, jog.Update(State(), Speed(x: 5), 1).Position.X, 6);
        }
    }
}
