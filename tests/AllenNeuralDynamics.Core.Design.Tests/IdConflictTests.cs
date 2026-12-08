using System;
using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    /// <summary>
    /// Two of the same visualizer in one panel must not share ImGui IDs: ImGui reports
    /// "2 visible items with conflicting ID" when the mouse is over such an item.
    /// </summary>
    public class IdConflictTests
    {
        [Fact]
        public void SingleViewsHaveNoIdConflicts()
        {
            var log = new SoftwareEventLog(capacity: 100);
            for (int i = 0; i < 50; i++) log.Add(new SoftwareEvent { Name = "E" + (i % 3), Timestamp = i, FrameIndex = i, Data = i });
            var events = new SoftwareEventLogView(log);
            var launcher = new LauncherVisualizer.LauncherState();
            var launcherSettings = new LauncherVisualizer { Subject = "123456" };
            var editor = new PropertyEditorState<PropertyEditorTests.Settings>();
            editor.Receive(new PropertyEditorTests.Settings());
            using (var gui = new HeadlessImGui(800, 600))
            {
                Assert.Empty(gui.FindIdConflicts(() => { AindImGuiStyle.Apply(); events.Draw(); }, step: 16f));
                Assert.Empty(gui.FindIdConflicts(() => launcher.Draw(launcherSettings), step: 16f));
                Assert.Empty(gui.FindIdConflicts(() => editor.Draw(), step: 16f));
                Assert.Empty(gui.FindIdConflicts(() => TableVisualizer.Draw(new PropertyEditorTests.Settings(), false, true), step: 16f));
            }
        }

        [Fact]
        public void TwoOfEachViewInOnePanelHaveNoIdConflicts()
        {
            var log = new SoftwareEventLog(capacity: 100);
            for (int i = 0; i < 20; i++) log.Add(new SoftwareEvent { Name = "E" + (i % 3), Timestamp = i, FrameIndex = i, Data = i });
            var events1 = new SoftwareEventLogView(log);
            var events2 = new SoftwareEventLogView(log);
            var editor1 = new PropertyEditorState<PropertyEditorTests.Settings>();
            var editor2 = new PropertyEditorState<PropertyEditorTests.Settings>();
            editor1.Receive(new PropertyEditorTests.Settings());
            editor2.Receive(new PropertyEditorTests.Settings());
            var launcher1 = new LauncherVisualizer.LauncherState();
            var launcher2 = new LauncherVisualizer.LauncherState();
            var launcherSettings = new LauncherVisualizer { Subject = "123456" };
            using (var gui = new HeadlessImGui(800, 2400))
            {
                Assert.Empty(gui.FindIdConflicts(() => { AindImGuiStyle.Apply(); events1.Draw(); events2.Draw(); }, step: 16f));
                Assert.Empty(gui.FindIdConflicts(() => { editor1.Draw(); editor2.Draw(); }, step: 16f));
                Assert.Empty(gui.FindIdConflicts(() => { launcher1.Draw(launcherSettings); launcher2.Draw(launcherSettings); }, step: 16f));
                var ticks = new System.Reactive.Subjects.Subject<int>();
                var item = new PropertyEditorTests.Settings();
                using (new TableVisualizer { Item = item, IncludeInherited = true }.Process(ticks).Subscribe(_ => { }))
                using (new TableVisualizer { Item = item, IncludeInherited = true }.Process(ticks).Subscribe(_ => { }))
                {
                    Assert.Empty(gui.FindIdConflicts(() => ticks.OnNext(0), step: 16f));
                }
            }
        }
    }
}
