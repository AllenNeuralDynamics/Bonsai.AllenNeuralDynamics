using System;
using OpenCV.Net;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// A 256-bin histogram of an image per color channel, plus the exact share of pixels at or
    /// above / at or below the saturation thresholds and the mean level, in one pass.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One loop over the pixels covers 8-bit, 16-bit and 32-bit float images (OpenCV's histogram
    /// does not take 16-bit images). No buffers are allocated per call: the counts are reused.
    /// </para>
    /// <para>
    /// Bins span the full range of the depth (16-bit: 256 levels per bin; float: 0 to 1). The
    /// saturation counts use the raw pixel values, so they are exact for every depth. Color
    /// images use their gray level (as the overlay) for the saturation counts.
    /// </para>
    /// </remarks>
    internal sealed class ImageHistogram
    {
        public const int Bins = 256;

        readonly float[][] counts = { new float[Bins], new float[Bins], new float[Bins] };

        /// <summary>Gets the number of channels with counts (1 for gray, 3 for color).</summary>
        public int Channels { get; private set; }

        /// <summary>Gets the counts of channel <paramref name="channel"/> (B, G, R order for color).</summary>
        public float[] Counts(int channel) => counts[channel];

        /// <summary>Gets the number of pixels counted.</summary>
        public long Pixels { get; private set; }

        /// <summary>Gets the share of pixels at or above the high threshold, from 0 to 1.</summary>
        public double HighFraction { get; private set; }

        /// <summary>Gets the share of pixels at or below the low threshold, from 0 to 1.</summary>
        public double LowFraction { get; private set; }

        /// <summary>Gets the mean gray level, in raw pixel units.</summary>
        public double Mean { get; private set; }

        /// <summary>Gets the largest bin count over the channels shown.</summary>
        public float Peak { get; private set; }

        /// <summary>Gets the bin of a raw pixel value.</summary>
        public static int BinOf(double value, IplDepth depth)
        {
            var bin = depth == IplDepth.F32 ? value * Bins : value / (SaturationOverlay.FullScale(depth) + 1) * Bins;
            return (int)Math.Max(0, Math.Min(Bins - 1, Math.Floor(bin)));
        }

        /// <summary>Counts <paramref name="image"/>. Returns false for unsupported depths.</summary>
        public unsafe bool Compute(IplImage image, double lowThreshold, double highThreshold)
        {
            if (image == null) return false;
            var depth = image.Depth;
            if (depth != IplDepth.U8 && depth != IplDepth.U16 && depth != IplDepth.F32) return false;
            var channels = image.Channels;
            var shown = channels >= 3 ? 3 : 1;
            for (int c = 0; c < 3; c++) Array.Clear(counts[c], 0, Bins);

            long high = 0, low = 0;
            double sum = 0;
            var width = image.Width;
            var height = image.Height;
            var stride = image.WidthStep;
            var data = (byte*)image.ImageData.ToPointer();
            fixed (float* b0 = counts[0], b1 = counts[1], b2 = counts[2])
            {
                var bins = stackalloc float*[3];
                bins[0] = b0; bins[1] = b1; bins[2] = b2;
                for (int y = 0; y < height; y++)
                {
                    var row = data + (long)y * stride;
                    for (int x = 0; x < width; x++)
                    {
                        double level;
                        if (depth == IplDepth.U8)
                        {
                            var p = row + x * channels;
                            if (shown == 1)
                            {
                                level = p[0];
                                bins[0][p[0]]++;
                            }
                            else
                            {
                                bins[0][p[0]]++; bins[1][p[1]]++; bins[2][p[2]]++;
                                level = 0.114 * p[0] + 0.587 * p[1] + 0.299 * p[2];
                            }
                        }
                        else if (depth == IplDepth.U16)
                        {
                            var p = (ushort*)row + x * channels;
                            if (shown == 1)
                            {
                                level = p[0];
                                bins[0][p[0] >> 8]++;
                            }
                            else
                            {
                                bins[0][p[0] >> 8]++; bins[1][p[1] >> 8]++; bins[2][p[2] >> 8]++;
                                level = 0.114 * p[0] + 0.587 * p[1] + 0.299 * p[2];
                            }
                        }
                        else
                        {
                            var p = (float*)row + x * channels;
                            if (shown == 1)
                            {
                                level = p[0];
                                bins[0][FloatBin(p[0])]++;
                            }
                            else
                            {
                                bins[0][FloatBin(p[0])]++; bins[1][FloatBin(p[1])]++; bins[2][FloatBin(p[2])]++;
                                level = 0.114 * p[0] + 0.587 * p[1] + 0.299 * p[2];
                            }
                        }
                        sum += level;
                        if (level >= highThreshold) high++;
                        if (level <= lowThreshold) low++;
                    }
                }
            }

            var pixels = (long)width * height;
            Channels = shown;
            Pixels = pixels;
            HighFraction = pixels > 0 ? (double)high / pixels : 0;
            LowFraction = pixels > 0 ? (double)low / pixels : 0;
            Mean = pixels > 0 ? sum / pixels : 0;
            var peak = 0f;
            for (int c = 0; c < shown; c++)
            {
                foreach (var count in counts[c]) peak = Math.Max(peak, count);
            }
            Peak = peak;
            return true;
        }

        static int FloatBin(float value)
        {
            var bin = (int)(value * Bins);
            return bin < 0 ? 0 : bin >= Bins ? Bins - 1 : bin;
        }
    }
}
