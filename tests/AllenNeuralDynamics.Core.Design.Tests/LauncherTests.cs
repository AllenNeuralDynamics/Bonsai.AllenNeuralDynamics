using System.Linq;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class LauncherTests
    {
        [Fact]
        public void StartsWithoutWarning()
        {
            var state = new LauncherVisualizer.LauncherState();
            Assert.True(state.TryStart(null));
            Assert.Equal(new[] { LauncherCommandKind.StartExperiment }, state.TakeCommands().Select(c => c.Kind));
            Assert.Empty(state.TakeCommands());
        }

        [Fact]
        public void WarningNeedsConfirmationAndIsRecorded()
        {
            var state = new LauncherVisualizer.LauncherState();
            Assert.False(state.TryStart("Clock not synchronized"));
            Assert.Empty(state.TakeCommands());

            state.Start("Clock not synchronized");
            var commands = state.TakeCommands();
            Assert.Equal(new[] { LauncherCommandKind.HardwareQA, LauncherCommandKind.StartExperiment }, commands.Select(c => c.Kind));
            Assert.Equal("Clock not synchronized", commands[0].Text);
        }

        [Fact]
        public void IgnoresBlankNotes()
        {
            var state = new LauncherVisualizer.LauncherState();
            state.SendNote("  ");
            state.SendNote("Mouse groomed");
            Assert.Equal("Mouse groomed", Assert.Single(state.TakeCommands()).Text);
            Assert.Single(state.Notes);
        }

        [Fact]
        public void DrawsIdleAndRunningStates()
        {
            var settings = new LauncherVisualizer { Subject = "123456", StartWarning = "Check failed" };
            var state = new LauncherVisualizer.LauncherState();
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => Assert.Empty(state.Draw(settings)));
                settings.Running = true;
                state.SendNote("note");
                gui.Frames(2, () => state.Draw(settings));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void SoftStopThenEnd()
        {
            var state = new LauncherVisualizer.LauncherState();
            state.SoftStop();
            state.Stop();
            Assert.Equal(new[] { LauncherCommandKind.StopExperiment, LauncherCommandKind.EndExperiment }, state.TakeCommands().Select(c => c.Kind));
            Assert.True(state.Paused);
        }

        [Fact]
        public void DrawsStopAndEndWithoutErrors()
        {
            var settings = new LauncherVisualizer { ShowStop = true, ShowSession = false, Status = "Running", StartConfirmation = "Start subject 1?" };
            var state = new LauncherVisualizer.LauncherState();
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => state.Draw(settings));
                settings.Running = true;
                state.SendNote("note");
                gui.Frames(2, () => state.Draw(settings));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void DrawsButtonsAndNotesApart()
        {
            var buttons = new LauncherVisualizer { ShowNotes = false, ShowSession = false, ShowStop = true };
            var notes = new LauncherVisualizer { ShowButtons = false, ShowSession = false };
            var a = new LauncherVisualizer.LauncherState();
            var b = new LauncherVisualizer.LauncherState();
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => { a.Draw(buttons); b.Draw(notes); });
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void DrawsTheStatusBesideTheButtons()
        {
            var settings = new LauncherVisualizer { ShowNotes = false, ShowSession = false, ShowStop = true, StatusWidth = 160f, Status = "WaitingToStart" };
            var state = new LauncherVisualizer.LauncherState();
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => state.Draw(settings));
                settings.Running = true;
                gui.Frames(2, () => state.Draw(settings));
                Assert.Empty(gui.Errors);
            }
        }
    }
}
