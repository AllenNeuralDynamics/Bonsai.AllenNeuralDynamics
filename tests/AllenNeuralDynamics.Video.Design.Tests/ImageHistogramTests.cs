using AllenNeuralDynamics.Video.Design;
using OpenCV.Net;
using Xunit;

namespace AllenNeuralDynamics.Video.Design.Tests
{
    public class ImageHistogramTests
    {
        [Fact]
        public void CountsGray8AndExactSaturatedShares()
        {
            using (var image = new IplImage(new Size(10, 10), IplDepth.U8, 1))
            {
                image.SetZero();
                using (var roi = image.GetSubRect(new Rect(0, 0, 10, 2))) roi.Set(Scalar.All(255)); // 20 px saturated
                using (var roi = image.GetSubRect(new Rect(0, 2, 10, 3))) roi.Set(Scalar.All(100)); // 30 px mid
                var histogram = new ImageHistogram();
                Assert.True(histogram.Compute(image, 0, 255));
                Assert.Equal(1, histogram.Channels);
                Assert.Equal(100, histogram.Pixels);
                Assert.Equal(20f, histogram.Counts(0)[255]);
                Assert.Equal(30f, histogram.Counts(0)[100]);
                Assert.Equal(50f, histogram.Counts(0)[0]);
                Assert.Equal(0.2, histogram.HighFraction, 6);
                Assert.Equal(0.5, histogram.LowFraction, 6);
                Assert.Equal((20 * 255 + 30 * 100) / 100.0, histogram.Mean, 6);
            }
        }

        [Fact]
        public void Gray16UsesTopByteForBinsAndRawValuesForShares()
        {
            using (var image = new IplImage(new Size(4, 1), IplDepth.U16, 1))
            {
                image.SetZero();
                image[0, 0] = Scalar.All(65535);
                image[0, 1] = Scalar.All(256);
                var histogram = new ImageHistogram();
                Assert.True(histogram.Compute(image, 0, 65535));
                Assert.Equal(1f, histogram.Counts(0)[255]);
                Assert.Equal(1f, histogram.Counts(0)[1]);
                Assert.Equal(0.25, histogram.HighFraction, 6);
                Assert.Equal(0.5, histogram.LowFraction, 6);
            }
        }

        [Fact]
        public void ColorHasThreeChannels()
        {
            using (var image = new IplImage(new Size(3, 3), IplDepth.U8, 3))
            {
                image.Set(new Scalar(10, 20, 30));
                var histogram = new ImageHistogram();
                Assert.True(histogram.Compute(image, 0, 255));
                Assert.Equal(3, histogram.Channels);
                Assert.Equal(9f, histogram.Counts(0)[10]);
                Assert.Equal(9f, histogram.Counts(1)[20]);
                Assert.Equal(9f, histogram.Counts(2)[30]);
            }
        }
    }
}
