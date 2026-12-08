using System.IO;
using System.Xml;
using Bonsai;
using Bonsai.Expressions;
using Xunit;

namespace AllenNeuralDynamics.AindManipulator.Tests
{
    public class WorkflowTests
    {
        const string Header = @"<?xml version=""1.0"" encoding=""utf-8""?>
<WorkflowBuilder Version=""2.9.0""
                 xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance""
                 xmlns:p1=""clr-namespace:AllenNeuralDynamics.AindManipulator;assembly=AllenNeuralDynamics.AindManipulator""
                 xmlns:rx=""clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core""
                 xmlns=""https://bonsai-rx.org/2018/workflow"">
  <Workflow>
    <Nodes>";

        // The documented setup (docs/workflows/AindManipulatorFromDefault.bonsai), nodes 0-3.
        const string DeviceNodes = @"
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""p1:DefaultManipulatorSettings"" />
      </Expression>
      <Expression xsi:type=""rx:AsyncSubject"">
        <Name>ManipulatorSettings</Name>
      </Expression>
      <Expression xsi:type=""SubscribeSubject"">
        <Name>ManipulatorSettings</Name>
      </Expression>
      <Expression xsi:type=""IncludeWorkflow"" Path=""AllenNeuralDynamics.AindManipulator:CreateAindManipulator.bonsai"" />";

        const string DeviceEdges = @"
      <Edge From=""0"" To=""1"" Label=""Source1"" />
      <Edge From=""2"" To=""3"" Label=""Source1"" />";

        // The channel and the bridge, nodes 4-7.
        const string ChannelNodes = @"
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""p1:CreateManipulatorChannel"">
          <p1:Name>Left</p1:Name>
        </Combinator>
      </Expression>
      <Expression xsi:type=""rx:BehaviorSubject"">
        <Name>Manipulator</Name>
      </Expression>
      <Expression xsi:type=""SubscribeSubject"">
        <Name>Manipulator</Name>
      </Expression>
      <Expression xsi:type=""IncludeWorkflow"" Path=""AllenNeuralDynamics.AindManipulator:ConnectManipulatorChannel.bonsai"" />";

        const string ChannelEdges = @"
      <Edge From=""4"" To=""5"" Label=""Source1"" />
      <Edge From=""6"" To=""7"" Label=""Source1"" />";

        static string Workflow(string nodes, string edges)
        {
            return Header + nodes + @"
    </Nodes>
    <Edges>" + edges + @"
    </Edges>
  </Workflow>
</WorkflowBuilder>";
        }

        static void Build(string xml)
        {
            using (var reader = XmlReader.Create(new StringReader(xml)))
            {
                var builder = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader);
                Assert.NotNull(builder.Workflow.Build());
            }
        }

        [Fact]
        public void CreateAindManipulatorBuilds()
        {
            Build(Workflow(DeviceNodes, DeviceEdges));
        }

        [Fact]
        public void BridgeBuildsAgainstCreateAindManipulator()
        {
            Build(Workflow(DeviceNodes + ChannelNodes, DeviceEdges + ChannelEdges));
        }
    }
}
