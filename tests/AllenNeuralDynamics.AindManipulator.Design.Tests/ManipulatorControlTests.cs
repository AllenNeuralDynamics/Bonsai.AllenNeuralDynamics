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
        public void StepMovesOneAxisByTheStepSize()
        {
            var control = new ManipulatorControl { StepSize = 0.5 };
            var command = control.Step(State(), Axis.Y1, -1);
            Assert.Equal(ManipulatorCommandKind.MoveBy, command.Kind);
            Assert.Equal(-0.5, command.Position.Y1);
            Assert.Equal(0, command.Position.X);
        }

        [Fact]
        public void StepIsIgnoredWhileLockedOrHoming()
        {
            var control = new ManipulatorControl();
            Assert.False(control.CanMove(State(homed: false)));
            Assert.Null(control.Step(State(homed: false), Axis.X, 1));
            Assert.Null(control.Step(State(homing: true), Axis.X, 1));
            Assert.True(control.CanMove(State()));
        }

        static ManipulatorState Limited(double x, params Axis[] axes)
        {
            var calibration = new AindManipulatorCalibration
            {
                AxisConfiguration = axes.Select(axis => new AxisConfiguration { Axis = axis, MinLimit = 0, MaxLimit = 1 }).ToList()
            };
            return new ManipulatorState(new ManipulatorPosition { X = x }, false, true, false, calibration);
        }

        [Fact]
        public void StepStopsAtTheLimit()
        {
            var control = new ManipulatorControl { StepSize = 0.5 };
            Assert.Equal(0.2, control.Step(Limited(0.8, Axis.X), Axis.X, +1).Position.X, 6);
            Assert.Null(control.Step(Limited(1, Axis.X), Axis.X, +1));
            Assert.False(control.CanStep(Limited(1, Axis.X), Axis.X, +1));
            Assert.Equal(-0.5, control.Step(Limited(1, Axis.X), Axis.X, -1).Position.X, 6);
        }

        [Fact]
        public void DisabledAxesDoNotStep()
        {
            var control = new ManipulatorControl();
            var state = Limited(0.5, Axis.X);
            Assert.False(state.IsEnabled(Axis.Y2));
            Assert.Null(control.Step(state, Axis.Y2, +1));
        }

        [Fact]
        public void DrawsDisabledAxesAndBadCalibrations()
        {
            var panel = new AindManipulatorVisualizer.ManipulatorPanel(new AindManipulatorVisualizer());
            var channel = new ManipulatorChannel("ignored");
            using (var gui = new HeadlessImGui())
            {
                channel.Publish(Limited(0.5, Axis.X));
                gui.Frames(2, () => Assert.Empty(panel.Draw(channel, true)));
                channel.Publish(Limited(5, Axis.Y1, Axis.Z));
                gui.Frames(2, () => Assert.Empty(panel.Draw(channel, true)));
                var invalid = new AindManipulatorCalibration
                {
                    AxisConfiguration = new List<AxisConfiguration> { new AxisConfiguration { Axis = Axis.X, MinLimit = 2, MaxLimit = 1 } }
                };
                channel.Publish(new ManipulatorState(new ManipulatorPosition(), false, true, false, invalid));
                gui.Frames(2, () => Assert.Empty(panel.Draw(channel, true)));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void ClosingTheVisualizerStopsAJog()
        {
            var control = new ManipulatorControl();
            Update(control, State(), x: 1);
            Assert.Equal(ManipulatorCommandKind.Stop, control.Release().Kind);
        }

        [Fact]
        public void TwoManipulatorsInOnePanelHaveNoIdConflicts()
        {
            var left = new AindManipulatorVisualizer.ManipulatorPanel(new AindManipulatorVisualizer { Name = "Left" });
            var right = new AindManipulatorVisualizer.ManipulatorPanel(new AindManipulatorVisualizer { Name = "Right" });
            var channel = new ManipulatorChannel("ignored");
            channel.Publish(State(homed: true));
            using (var gui = new HeadlessImGui(900, 1400))
            {
                Assert.Empty(gui.FindIdConflicts(() =>
                {
                    left.Draw(channel, true);
                    right.Draw(channel, true);
                }, step: 16f));
            }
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
                panel.Yoked = false;
                gui.Frame(() => panel.Draw(channel, true));
                channel.Publish(State(homing: true));
                gui.Frame(() => panel.Draw(channel, true));
                gui.Frame(() => panel.Draw(channel, false));
                Assert.Empty(gui.Errors);
            }
        }

        [Theory]
        [InlineData(ManipulatorLayout.Horizontal, false)]
        [InlineData(ManipulatorLayout.Vertical, true)]
        [InlineData(ManipulatorLayout.Auto, false)]
        public void DrawsEachLayoutWithoutErrors(ManipulatorLayout layout, bool showTitle)
        {
            var settings = new AindManipulatorVisualizer { Layout = layout, ShowTitle = showTitle };
            var panel = new AindManipulatorVisualizer.ManipulatorPanel(settings);
            var channel = new ManipulatorChannel("ignored");
            channel.Publish(State(homed: true));
            using (var gui = new HeadlessImGui(400, 900))
            {
                gui.Frames(2, () => panel.Draw(channel, true));
                Assert.Empty(gui.Errors);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DrawsTheFloatingJogWithoutErrors(bool open)
        {
            var settings = new AindManipulatorVisualizer { JogPanel = JogPanelMode.Floating, Layout = ManipulatorLayout.Vertical };
            var panel = new AindManipulatorVisualizer.ManipulatorPanel(settings);
            panel.JogOpen = open;
            var channel = new ManipulatorChannel("ignored");
            channel.Publish(State(homed: true));
            using (var gui = new HeadlessImGui(400, 900))
            {
                gui.Frames(3, () => panel.Draw(channel, true));
                Assert.Empty(gui.Errors);
                Assert.Equal(open, panel.JogOpen);
            }
        }
    }
}
