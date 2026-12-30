using System;
using System.IO;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using System.Security;
using System.Threading.Tasks;
using System.Xml;
using Bonsai;
using Bonsai.Expressions;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class LogDataSchemaTests
    {
        const string Schema = "{\"ready\":true}";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SnapshotIsClosedWhenTheOneShotSourceCompletes(bool useModalityAndDevice)
        {
            var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var folder = useModalityAndDevice ? Path.Combine(root, "fib", "camera") : root;
            var path = Path.Combine(folder, "schema_output.json");
            var modality = useModalityAndDevice ? "<Modality>Fib</Modality>" : "<Modality xsi:nil=\"true\" />";
            var device = useModalityAndDevice ? "<DeviceName>camera</DeviceName>" : "<DeviceName xsi:nil=\"true\" />";
            var xml = $@"<WorkflowBuilder Version=""2.9.0""
                 xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance""
                 xmlns:rx=""clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core""
                 xmlns=""https://bonsai-rx.org/2018/workflow"">
  <Workflow>
    <Nodes>
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""StringProperty""><Value>{SecurityElement.Escape(root)}</Value></Combinator>
      </Expression>
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""rx:Take""><rx:Count>1</rx:Count></Combinator>
      </Expression>
      <Expression xsi:type=""rx:AsyncSubject""><Name>EpochPath</Name></Expression>
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""StringProperty""><Value>{Schema}</Value></Combinator>
      </Expression>
      <Expression xsi:type=""Combinator"">
        <Combinator xsi:type=""rx:Take""><rx:Count>1</rx:Count></Combinator>
      </Expression>
      <Expression xsi:type=""rx:AsyncSubject""><Name>Schema</Name></Expression>
      <Expression xsi:type=""SubscribeSubject""><Name>Schema</Name></Expression>
      <Expression xsi:type=""IncludeWorkflow"" Path=""AllenNeuralDynamics.Core:LogDataSchema.bonsai"">
        <SubjectName>EpochPath</SubjectName>
        {modality}
        {device}
        <LogName>schema_output</LogName>
      </Expression>
      <Expression xsi:type=""WorkflowOutput"" />
    </Nodes>
    <Edges>
      <Edge From=""0"" To=""1"" Label=""Source1"" />
      <Edge From=""1"" To=""2"" Label=""Source1"" />
      <Edge From=""3"" To=""4"" Label=""Source1"" />
      <Edge From=""4"" To=""5"" Label=""Source1"" />
      <Edge From=""6"" To=""7"" Label=""Source1"" />
      <Edge From=""7"" To=""8"" Label=""Source1"" />
    </Edges>
  </Workflow>
</WorkflowBuilder>
";

            try
            {
                using (var reader = XmlReader.Create(new StringReader(xml)))
                {
                    var builder = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader);
                    var result = await builder.Workflow.BuildObservable<string>()
                        .Do(_ => { }, () =>
                        {
                            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                            using (var snapshot = new StreamReader(stream))
                            {
                                Assert.Equal(Schema, snapshot.ReadToEnd());
                            }
                        })
                        .Timeout(TimeSpan.FromSeconds(5))
                        .ToTask();
                    Assert.Equal(Schema, result);
                    await Assert.ThrowsAsync<IOException>(() => builder.Workflow.BuildObservable<string>()
                        .Timeout(TimeSpan.FromSeconds(5))
                        .ToTask());
                    Assert.Equal(Schema, File.ReadAllText(path));
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }
    }
}
