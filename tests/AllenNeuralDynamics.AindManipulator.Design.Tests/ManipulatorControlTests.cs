using System.Collections.Generic;
using System.Linq;
using AllenNeuralDynamics.Core.Design.Tests;
using Xunit;

namespace AllenNeuralDynamics.AindManipulator.Design.Tests
{
    public class ManipulatorControlTests
    {
        static ManipulatorState State(bool homed = true, bool homing = false)
        {
            return new ManipulatorState(new ManipulatorPosition(), false, homed, homing, null);
        }

        static List<ManipulatorCommand> Update(ManipulatorControl control, ManipulatorState state, double x = 0, double y1 = 0, double elapsed = 0.1)
        {
            var commands = new List<ManipulatorCommand>();
            control.Update(state, new ManipulatorPosition { X = x, Y1 = y1 }, elapsed, commands);
            return commands;
        }

        [Fact]
        public void LockedUntilHomed()
        {
            var control = new ManipulatorControl();
            Assert.True(control.IsLocked(State(homed: false)));
            Assert.Empty(Update(control, State(homed: false), x: 1));
            Assert.False(control.IsLocked(State(homed: true)));
        }

        [Fact]
        public void UnlockingBeforeHomingNeedsConfirmation()
        {
            var control = new ManipulatorControl();
            var state = State(homed: false);
            Assert.True(control.UnlockNeedsConfirmation(state));
            Assert.False(control.Unlock(state, confirmed: false));
            Assert.True(control.IsLocked(state));
            Assert.True(control.Unlock(state, confirmed: true));
            Assert.False(control.IsLocked(state));
            Assert.Equal(ManipulatorCommandKind.MoveTo, Update(control, state, x: 1).Single().Kind);
        }

        [Fact]
        public void UserLockWinsOverHoming()
        {
            var control = new ManipulatorControl();
            control.Lock();
            Assert.True(control.IsLocked(State(homed: true)));
            Assert.False(control.UnlockNeedsConfirmation(State(homed: true)));
            Assert.True(control.Unlock(State(homed: true), confirmed: false));
        }

        [Fact]
        public void LockingDuringJogStops()
        {
            var control = new ManipulatorControl();
            Update(control, State(), x: 1);
            control.Lock();
            Assert.Equal(ManipulatorCommandKind.Stop, Update(control, State(), x: 1).Single().Kind);
        }

        [Fact]
        public void HomingDisablesMotion()
        {
            var control = new ManipulatorControl();
            Assert.Empty(Update(control, State(homing: true), x: 1));
        }

        [Fact]
        public void DeadZoneIgnoresSmallDeflections()
        {
            var control = new ManipulatorControl();
            Assert.Empty(Update(control, State(), x: 0.01));
        }

        [Fact]
        public void StepModeMovesOneStepPerPush()
        {
            var control = new ManipulatorControl { Mode = ManipulatorJogMode.Step, StepSize = 0.5 };
            var first = Update(control, State(), y1: -1).Single();
            Assert.Equal(ManipulatorCommandKind.MoveBy, first.Kind);
            Assert.Equal(-0.5, first.Position.Y1);
            Assert.Equal(0, first.Position.X);

            Assert.Empty(Update(control, State(), y1: -1));
            Assert.Empty(Update(control, State(), y1: 0));
            Assert.Single(Update(control, State(), y1: -1));
        }

        [Fact]
        public void ClosingTheVisualizerStopsAJog()
        {
            var control = new ManipulatorControl();
            Update(control, State(), x: 1);
            Assert.Equal(ManipulatorCommandKind.Stop, control.Release().Kind);
        }

        [Fact]
        public void DrawsEveryStateWithoutErrors()
        {
            var settings = new AindManipulatorVisualizer { Name = "Left arm" };
            var panel = new AindManipulatorVisualizer.ManipulatorPanel(settings);
            var channel = new ManipulatorChannel("ignored");
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => Assert.Empty(panel.Draw(null, true)));
                gui.Frame(() => Assert.Empty(panel.Draw(channel, true)));
                channel.Publish(State(homed: false));
                gui.Frames(2, () => Assert.Empty(panel.Draw(channel, true)));
                channel.Publish(State(homed: true));
                gui.Frames(2, () => Assert.Empty(panel.Draw(channel, true)));
                panel.Control.Mode = ManipulatorJogMode.Step;
                gui.Frame(() => panel.Draw(channel, true));
                channel.Publish(State(homing: true));
                gui.Frame(() => panel.Draw(channel, true));
                gui.Frame(() => panel.Draw(channel, false));
                Assert.Empty(gui.Errors);
            }
        }
    }
}
