using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class TableVisualizerTests
    {
        [Fact]
        public void DrawsInlineChipsWithoutErrors()
        {
            var item = new { Subject = "000000", Stage = "Learning", Rewards = 34, Elapsed = "00:12:31" };
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => TableVisualizer.DrawInline(item, false));
                gui.Frames(1, () => TableVisualizer.DrawInline(null, false));
                Assert.Empty(gui.Errors);
            }
        }
    }
}
