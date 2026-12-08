using System;
using OpenCV.Net;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// Builds an RGBA overlay that paints pixels at or above the high threshold red and pixels at
    /// or below the low threshold blue. Multi-channel images use their gray level.
    /// </summary>
    /// <remarks>
    /// Replaces the shader of the WinForms <c>IplImageSaturationVisualizer</c>: the ImGui backend
    /// draws images with its own shader, so the overlay is drawn as a second, transparent texture.
    /// Buffers are reused while the image size stays the same.
    /// </remarks>
    internal sealed class SaturationOverlay : IDisposable
    {
        IplImage gray;
        IplImage high;
        IplImage low;
        IplImage alpha;
        IplImage rgba;

        /// <summary>Gets the largest value of a pixel of <paramref name="depth"/>.</summary>
        public static double FullScale(IplDepth depth)
        {
            switch (depth)
            {
                case IplDepth.U8: return byte.MaxValue;
                case IplDepth.S8: return sbyte.MaxValue;
                case IplDepth.U16: return ushort.MaxValue;
                case IplDepth.S16: return short.MaxValue;
                case IplDepth.S32: return int.MaxValue;
                default: return 1.0; // F32 / F64 images are usually normalized.
            }
        }

        /// <summary>
        /// Computes the overlay of <paramref name="image"/>. The returned image is owned by this
        /// object and is overwritten by the next call.
        /// </summary>
        /// <param name="image">The camera image.</param>
        /// <param name="lowThreshold">Pixels at or below this value are painted blue (raw pixel units).</param>
        /// <param name="highThreshold">Pixels at or above this value are painted red (raw pixel units).</param>
        /// <param name="opacity">The opacity of the painted pixels, from 0 to 1.</param>
        public IplImage Compute(IplImage image, double lowThreshold, double highThreshold, float opacity)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            Ensure(image);

            IplImage source = image;
            if (image.Channels > 1)
            {
                CV.CvtColor(image, gray, image.Channels == 4 ? ColorConversion.Bgra2Gray : ColorConversion.Bgr2Gray);
                source = gray;
            }

            CV.CmpS(source, highThreshold, high, ComparisonOperation.GreaterOrEqual);
            CV.CmpS(source, lowThreshold, low, ComparisonOperation.LessOrEqual);
            CV.Or(high, low, alpha);
            opacity = Math.Max(0, Math.Min(1, opacity));
            if (opacity < 1) CV.ConvertScale(alpha, alpha, opacity, 0);
            // Byte order R, G, B, A, as uploaded to the texture. Green is never written (null),
            // so it stays zero from the allocation: no extra zero image.
            CV.Merge(high, null, low, alpha, rgba);
            return rgba;
        }

        void Ensure(IplImage image)
        {
            if (rgba != null && rgba.Size == image.Size && (image.Channels == 1 || (gray != null && gray.Depth == image.Depth))) return;
            Dispose();
            // The gray buffer is only needed to convert multi-channel images.
            if (image.Channels > 1) gray = new IplImage(image.Size, image.Depth, 1);
            high = new IplImage(image.Size, IplDepth.U8, 1);
            low = new IplImage(image.Size, IplDepth.U8, 1);
            alpha = new IplImage(image.Size, IplDepth.U8, 1);
            rgba = new IplImage(image.Size, IplDepth.U8, 4);
            rgba.SetZero();
        }

        public void Dispose()
        {
            gray?.Dispose();
            high?.Dispose();
            low?.Dispose();
            alpha?.Dispose();
            rgba?.Dispose();
            gray = high = low = alpha = rgba = null;
        }
    }
}
