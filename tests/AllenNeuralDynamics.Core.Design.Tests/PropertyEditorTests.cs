using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class PropertyEditorTests
    {
        public enum Mode { A, B }

        public class Nested
        {
            public double Gain { get; set; } = 1;
        }

        public class Settings
        {
            [Category("Motion")]
            [Description("Speed in mm/s")]
            [Bonsai.Range(0, 10)]
            public double Speed { get; set; } = 2;

            [Category("Motion")]
            public int Steps { get; set; } = 3;

            public bool Enabled { get; set; } = true;
            public string Label { get; set; } = "x";
            public Mode Kind { get; set; }
            public float? Optional { get; set; }
            public byte Small { get; set; }

            [ReadOnly(true)]
            public string Locked { get; set; } = "fixed";

            [Browsable(false)]
            public string Hidden { get; set; }

            public string Computed => Label + "!";
            public List<int> Values { get; set; } = new List<int> { 1, 2 };
            public Nested Child { get; set; } = new Nested();
        }

        [Fact]
        public void BuildsMemberListFromAttributes()
        {
            var properties = PropertyEditor.GetProperties(typeof(Settings));
            var names = properties.Select(p => p.Name).ToList();
            Assert.DoesNotContain("Hidden", names);
            Assert.Equal(new[] { "Speed", "Steps" }, names.Skip(names.Count - 2));
            Assert.True(properties.Single(p => p.Name == "Locked").ReadOnly);
            Assert.True(properties.Single(p => p.Name == "Computed").ReadOnly);
            Assert.True(properties.Single(p => p.Name == "Child").IsNested);
            Assert.True(properties.Single(p => p.Name == "Optional").IsNullable);
            Assert.Equal(10m, properties.Single(p => p.Name == "Speed").Range.Maximum);
            Assert.Same(properties, PropertyEditor.GetProperties(typeof(Settings)));
        }

        [Fact]
        public void DrawsEveryKindOfPropertyWithoutErrors()
        {
            var settings = new Settings { Optional = 1.5f };
            using (var gui = new HeadlessImGui())
            {
                gui.Frames(2, () => Assert.False(PropertyEditor.Draw(settings)));
                gui.Frame(() => PropertyEditor.Draw(null));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void EditsAPrivateCopy()
        {
            var state = new PropertyEditorState<Settings>();
            var input = new Settings();
            state.Receive(input);
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => Assert.Null(state.Draw()));
                Assert.NotSame(input, state.Draft);
                Assert.NotSame(input.Child, state.Draft.Child);
                Assert.Equal(input.Speed, state.Draft.Speed);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void ImmediateModeEmitsCopyOnEdit()
        {
            var state = new PropertyEditorState<Settings> { Mode = PropertyEditMode.Immediate };
            state.Receive(new Settings());
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => state.Draw());
                state.Draft.Speed = 7;
                var emitted = state.OnEdited();
                Assert.Equal(7, emitted.Speed);
                Assert.NotSame(state.Draft, emitted);
            }
        }

        [Fact]
        public void ApplyModeKeepsEditsWhenInputChanges()
        {
            var state = new PropertyEditorState<Settings>();
            state.Receive(new Settings { Speed = 1 });
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => state.Draw());
                state.Draft.Speed = 5;
                Assert.Null(state.OnEdited());
                Assert.True(state.IsDirty);

                state.Receive(new Settings { Speed = 9 });
                gui.Frame(() => state.Draw());
                Assert.Equal(5, state.Draft.Speed);
                Assert.True(state.InputChanged);

                state.Revert();
                Assert.Equal(9, state.Draft.Speed);
                Assert.False(state.IsDirty);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void TableVisualizerDrawsWithoutErrors()
        {
            using (var gui = new HeadlessImGui())
            {
                gui.Frame(() => TableVisualizer.Draw(new Settings(), hideHeader: false, includeInherited: true));
                gui.Frame(() => TableVisualizer.Draw(null, true, false));
                Assert.Empty(gui.Errors);
            }
        }
    }
}
