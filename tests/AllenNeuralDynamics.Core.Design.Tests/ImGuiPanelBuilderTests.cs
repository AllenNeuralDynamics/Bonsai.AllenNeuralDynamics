using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reactive;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class ImGuiPanelBuilderTests
    {
        [Fact]
        public void BuildsFrameStream()
        {
            var builder = new ImGuiPanelBuilder();
            var expression = builder.Build(Enumerable.Empty<Expression>());
            Assert.Equal(typeof(IObservable<Unit>), expression.Type);

            var frames = Expression.Lambda<Func<IObservable<Unit>>>(expression).Compile()();
            Assert.NotNull(frames);
        }
    }
}
