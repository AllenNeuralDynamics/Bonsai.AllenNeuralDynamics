using System;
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
        // Walk up from the test binaries to the repository. CallerFilePath can't be used: CI builds
        // are deterministic and map source paths to "/_/".
        static string DocsWorkflow(string name)
        {
            for (var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); dir != null; dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "docs", "workflows", name);
                if (File.Exists(path)) return path;
            }
            throw new FileNotFoundException("Docs workflow not found above the test directory.", name);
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
