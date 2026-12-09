using System.Numerics;
using Xunit;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class ImGuiRegionBuilderTests
    {
        [Theory]
        [InlineData(0.5f, 600f, 600f, 5f, 40f, 295f)]   // half the window, less spacing
        [InlineData(0f, 600f, 250f, 5f, 40f, 250f)]     // 0 fills what is left
        [InlineData(0.9f, 600f, 300f, 5f, 40f, 300f)]   // never more than what is left
        [InlineData(0.01f, 600f, 600f, 5f, 40f, 40f)]   // never less than the minimum
        public void ComputesHeight(float fraction, float window, float available, float spacing, float min, float expected)
        {
            Assert.Equal(expected, ImGuiRegionBuilder.ComputeHeight(fraction, window, available, spacing, min), 3);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RowsFillTheWindowWithoutErrors(bool card)
        {
            using (var gui = new HeadlessImGui(800, 600))
            {
                var bottom = 0f;
                gui.Frames(3, () =>
                {
                    AindImGuiStyle.Apply();
                    if (ImGuiRegionBuilder.Begin("##a", -1f, 0.4f, 40f, "Top", card)) ImGui.Text("a");
                    ImGuiRegionBuilder.End(card);
                    if (ImGuiRegionBuilder.Begin("##b", -1f, 0f, 40f, null, card))
                    {
                        if (ImGui.BeginTable("##t", 2))
                        {
                            ImGui.TableNextColumn(); ImGui.Text("left");
                            ImGui.TableNextColumn(); ImGui.Text("right");
                            ImGui.EndTable();
                        }
                    }
                    ImGuiRegionBuilder.End(card);
                    bottom = ImGui.GetItemRectMax().Y;
                });
                Assert.Empty(gui.Errors);
                var padding = ImGui.GetStyle().WindowPadding.Y;
                Assert.InRange(bottom, 600f - padding - 2f, 600f - padding + 2f);
            }
        }
    
        [Fact]
        public void RowsWithTopKeepTheirPlaceWhateverTheDrawingOrder()
        {
            using (var gui = new HeadlessImGui(800, 600))
            {
                float bottomTop = 0, topTop = 0, topBottom = 0;
                gui.Frames(3, () =>
                {
                    AindImGuiStyle.Apply();
                    // The bottom row is drawn first.
                    ImGuiRegionBuilder.Begin("##bottom", 0.5f, 0f, 40f, null, true);
                    ImGuiRegionBuilder.End(true);
                    bottomTop = ImGui.GetItemRectMin().Y;
                    ImGuiRegionBuilder.Begin("##top", 0f, 0.5f, 40f, null, true);
                    ImGuiRegionBuilder.End(true);
                    topTop = ImGui.GetItemRectMin().Y;
                    topBottom = ImGui.GetItemRectMax().Y;
                });
                Assert.Empty(gui.Errors);
                Assert.True(topTop < bottomTop, $"top row at {topTop}, bottom row at {bottomTop}");
                Assert.True(topBottom <= bottomTop, $"top row ends at {topBottom}, bottom row starts at {bottomTop}");
            }
        }
    }
}
