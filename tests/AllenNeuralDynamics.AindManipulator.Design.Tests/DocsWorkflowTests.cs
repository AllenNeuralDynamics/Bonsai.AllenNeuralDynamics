using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using Bonsai;
using Bonsai.Expressions;
using Xunit;

namespace AllenNeuralDynamics.AindManipulator.Design.Tests
{
    public class DocsWorkflowTests
    {
        static string DocsWorkflow(string name, [CallerFilePath] string thisFile = "")
        {
            return Path.Combine(Path.GetDirectoryName(thisFile), "..", "..", "docs", "workflows", name);
        }

        [Fact]
        public void ImGuiExampleBuilds()
        {
            // Make sure the Design assemblies are loaded before the workflow names them.
            RuntimeHelpers.RunClassConstructor(typeof(AindManipulatorVisualizer).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(AllenNeuralDynamics.Core.Design.ImGuiPanelBuilder).TypeHandle);
            using (var reader = XmlReader.Create(DocsWorkflow("AindManipulatorImGui.bonsai")))
            {
                var builder = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader);
                Assert.NotNull(builder.Workflow.Build());
            }
        }
    }
}
