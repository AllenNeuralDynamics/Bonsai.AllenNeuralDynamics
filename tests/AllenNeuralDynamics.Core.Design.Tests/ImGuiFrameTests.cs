using System.Numerics;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Hexa.NET.ImGui;
using Xunit;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class ImGuiFrameTests
    {
        [Fact]
        public void HarnessCollectsRecoverableErrors()
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => ImGui.PushStyleColor(ImGuiCol.Text, Vector4.One));
                Assert.NotEmpty(gui.Errors);
            }
        }

        [Theory]
        [InlineData(ImGuiTheme.Dark)]
        [InlineData(ImGuiTheme.Light)]
        public void StyleAppliesWithoutErrors(ImGuiTheme theme)
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(3, () => AindImGuiStyle.Apply(theme));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void DarkThemeSetsWindowBackground()
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => AindImGuiStyle.Apply(ImGuiTheme.Dark));
                Assert.Equal(AindImGuiStyle.DarkBackground, ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]);
            }
        }

        [Fact]
        public void DpiScaleIsAppliedOnce()
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => ImGuiDpi.Apply(1f));
                var padding = ImGui.GetStyle().FramePadding;

                gui.Frame(() => ImGuiDpi.Apply(2f));
                gui.Frame(() => ImGuiDpi.Apply(2f));
                Assert.Equal(padding * 2f, ImGui.GetStyle().FramePadding);
                Assert.Equal(2f, ImGuiDpi.Scale);
                gui.Frame(() => Assert.Equal(20f, ImGuiDpi.Px(10f)));
            }
        }

        [Fact]
        public void WidgetsDrawWithoutErrors()
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () =>
                {
                    AindImGuiStyle.Apply();
                    ImGuiWidgets.SectionHeader("Section");
                    ImGuiWidgets.ColoredButton("Start", ImGuiWidgets.Primary);
                    ImGuiWidgets.Pill("Live", ImGuiWidgets.Good, true);
                    ImGuiWidgets.Tile("##tile", "Rate", "60 Hz", ImGuiWidgets.Good, new Vector2(100, 50));
                    ImGuiWidgets.HelpMarker("Help");
                    Assert.False(ImGuiWidgets.ConfirmButton("Unlock", "Unlock the manipulator?", ImGuiWidgets.Danger));
                });
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void SoftwareEventLogViewDrawsEmptyAndFullLogs()
        {
            var log = new SoftwareEventLog(capacity: 5000);
            var view = new SoftwareEventLogView(log);
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => { AindImGuiStyle.Apply(); view.Draw(); });
                for (int i = 0; i < 6000; i++)
                {
                    log.Add(new SoftwareEvent { Name = "E" + (i % 7), Timestamp = i, FrameIndex = i, Data = new { Index = i } });
                }
                gui.Frames(3, () => { AindImGuiStyle.Apply(); view.Draw(); });
                Assert.Equal(5000, view.Rows.Count);

                view.Select(view.Rows[10]);
                gui.Frames(2, () => { AindImGuiStyle.Apply(); view.Draw(); });
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void PausedViewKeepsRowsWhileRecording()
        {
            var log = new SoftwareEventLog();
            var view = new SoftwareEventLogView(log);
            using (var gui = new HeadlessImGui())
            {
                log.Add(new SoftwareEvent { Name = "A" });
                gui.Frame(view.Draw);
                view.Paused = true;
                log.Add(new SoftwareEvent { Name = "B" });
                gui.Frame(view.Draw);
                Assert.Single(view.Rows);

                view.Paused = false;
                gui.Frame(view.Draw);
                Assert.Equal(2, view.Rows.Count);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void ViewAppliesFilter()
        {
            var log = new SoftwareEventLog();
            var view = new SoftwareEventLogView(log);
            log.Add(new SoftwareEvent { Name = "GiveReward" });
            log.Add(new SoftwareEvent { Name = "Lick" });
            view.Filter.Text = "lick";
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(view.Draw);
                Assert.Equal("Lick", Assert.Single(view.Rows).Name);
            }
        }
    }
}
