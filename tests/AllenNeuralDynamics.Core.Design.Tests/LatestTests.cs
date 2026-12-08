using System;
using System.Reactive.Subjects;
using Xunit;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    public class LatestTests
    {
        [Fact]
        public void TracksLatestValueAndVersion()
        {
            var latest = new Latest<string>();
            var source = new Subject<string>();
            Exception error = null;
            using (latest.Track(source, e => error = e))
            {
                Assert.False(latest.HasValue);
                source.OnNext("a");
                source.OnNext("b");
                Assert.Equal("b", latest.Value);
                Assert.Equal(2, latest.Version);

                var failure = new InvalidOperationException();
                source.OnError(failure);
                Assert.Same(failure, error);
            }
        }
    }
}
