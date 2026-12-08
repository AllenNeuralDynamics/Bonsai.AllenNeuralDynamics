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

        [Theory]
        [InlineData(50, 50, 20)]
        [InlineData(0, 1, 1000)]
        [InlineData(1000, 240, 4)]
        [InlineData(30, 30, 33)]
        public void ClampsFrameRate(double requested, double expected, int interval)
        {
            var builder = new ImGuiPanelBuilder { FrameRate = requested };
            Assert.Equal(expected, builder.FrameRate);
            Assert.Equal(interval, builder.FrameInterval);
        }
    }
}
