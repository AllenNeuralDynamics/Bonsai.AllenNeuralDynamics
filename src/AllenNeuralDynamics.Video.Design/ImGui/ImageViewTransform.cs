using System;
using System.Numerics;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>Specifies a clockwise rotation of a displayed image, in quarter turns.</summary>
    public enum ImageRotation
    {
        /// <summary>No rotation.</summary>
        None = 0,

        /// <summary>90 degrees clockwise.</summary>
        Clockwise90 = 1,

        /// <summary>180 degrees.</summary>
        Rotate180 = 2,

        /// <summary>90 degrees counter-clockwise (270 clockwise).</summary>
        Clockwise270 = 3
    }

    /// <summary>
    /// Maps an image to a screen region and back: fit preserving the aspect ratio, zoom about a
    /// point, pan, flips and quarter-turn rotations. Pure math, so it is testable without a GPU.
    /// </summary>
    /// <remarks>
    /// The flips are applied in image space and the rotation after them, as the image is shown.
    /// Zoom is relative to the fit (1 = whole image visible).
    /// </remarks>
    internal sealed class ImageViewTransform
    {
        internal const float MinZoom = 1f;
        internal const float MaxZoom = 64f;

        /// <summary>Gets or sets the zoom relative to the fit, from 1 to 64.</summary>
        public float Zoom { get; private set; } = 1f;

        /// <summary>Gets the offset of the image centre from the region centre, in screen pixels.</summary>
        public Vector2 Pan { get; private set; }

        public bool FlipHorizontal { get; set; }
        public bool FlipVertical { get; set; }
        public ImageRotation Rotation { get; set; }

        /// <summary>Restores the fit: zoom 1, no pan.</summary>
        public void Reset()
        {
            Zoom = 1f;
            Pan = Vector2.Zero;
        }

        /// <summary>Gets the size of the image as shown (width and height swap for quarter turns).</summary>
        public Vector2 DisplayedImageSize(Vector2 imageSize)
        {
            return ((int)Rotation & 1) == 1 ? new Vector2(imageSize.Y, imageSize.X) : imageSize;
        }

        /// <summary>Gets the screen pixels per image pixel.</summary>
        public float Scale(Vector2 imageSize, Vector2 regionSize)
        {
            var shown = DisplayedImageSize(imageSize);
            if (shown.X <= 0 || shown.Y <= 0 || regionSize.X <= 0 || regionSize.Y <= 0) return 0;
            return Math.Min(regionSize.X / shown.X, regionSize.Y / shown.Y) * Zoom;
        }

        /// <summary>Gets the screen rectangle the image covers (may extend past the region when zoomed).</summary>
        public void ImageRect(Vector2 imageSize, Vector2 regionMin, Vector2 regionSize, out Vector2 min, out Vector2 max)
        {
            var size = DisplayedImageSize(imageSize) * Scale(imageSize, regionSize);
            var center = regionMin + regionSize / 2 + Pan;
            min = center - size / 2;
            max = center + size / 2;
        }

        /// <summary>
        /// Gets the texture coordinates to draw at the displayed top-left, top-right, bottom-right
        /// and bottom-left corners.
        /// </summary>
        public void CornerUVs(out Vector2 topLeft, out Vector2 topRight, out Vector2 bottomRight, out Vector2 bottomLeft)
        {
            topLeft = DisplayedToImage(new Vector2(0, 0));
            topRight = DisplayedToImage(new Vector2(1, 0));
            bottomRight = DisplayedToImage(new Vector2(1, 1));
            bottomLeft = DisplayedToImage(new Vector2(0, 1));
        }

        /// <summary>
        /// Maps normalized displayed coordinates (0 to 1 across the shown image) to normalized
        /// image coordinates: undoes the rotation, then the flips.
        /// </summary>
        public Vector2 DisplayedToImage(Vector2 displayed)
        {
            var uv = displayed;
            // Undo each clockwise quarter turn: displayed (u', v') came from image (v', 1 - u').
            for (int i = 0; i < ((int)Rotation & 3); i++)
            {
                uv = new Vector2(uv.Y, 1 - uv.X);
            }
            if (FlipHorizontal) uv.X = 1 - uv.X;
            if (FlipVertical) uv.Y = 1 - uv.Y;
            return uv;
        }

        /// <summary>
        /// Returns the image pixel under <paramref name="screen"/>, or false when the point is
        /// outside the image.
        /// </summary>
        public bool ScreenToPixel(Vector2 screen, Vector2 imageSize, Vector2 regionMin, Vector2 regionSize, out int x, out int y)
        {
            x = y = -1;
            ImageRect(imageSize, regionMin, regionSize, out var min, out var max);
            var extent = max - min;
            if (extent.X <= 0 || extent.Y <= 0) return false;
            var displayed = (screen - min) / extent;
            if (displayed.X < 0 || displayed.Y < 0 || displayed.X >= 1 || displayed.Y >= 1) return false;
            var uv = DisplayedToImage(displayed);
            x = Math.Min((int)imageSize.X - 1, Math.Max(0, (int)Math.Floor(uv.X * imageSize.X)));
            y = Math.Min((int)imageSize.Y - 1, Math.Max(0, (int)Math.Floor(uv.Y * imageSize.Y)));
            return true;
        }

        /// <summary>
        /// Multiplies the zoom by <paramref name="factor"/>, keeping the point under
        /// <paramref name="anchor"/> (screen) fixed.
        /// </summary>
        public void ZoomAt(float factor, Vector2 anchor, Vector2 imageSize, Vector2 regionMin, Vector2 regionSize)
        {
            var next = Math.Max(MinZoom, Math.Min(MaxZoom, Zoom * factor));
            if (next == Zoom) return;
            var fromCenter = anchor - (regionMin + regionSize / 2);
            // The image point under the anchor sits at (fromCenter - Pan) from the image centre;
            // scaling keeps it under the anchor.
            Pan = fromCenter - (fromCenter - Pan) * (next / Zoom);
            Zoom = next;
            ClampPan(imageSize, regionSize);
        }

        /// <summary>Moves the image by <paramref name="delta"/> screen pixels.</summary>
        public void PanBy(Vector2 delta, Vector2 imageSize, Vector2 regionSize)
        {
            Pan += delta;
            ClampPan(imageSize, regionSize);
        }

        // The image may not be dragged away from the region: at most its overflow on each side.
        void ClampPan(Vector2 imageSize, Vector2 regionSize)
        {
            var size = DisplayedImageSize(imageSize) * Scale(imageSize, regionSize);
            var limit = Vector2.Max(Vector2.Zero, (size - regionSize) / 2);
            Pan = Vector2.Clamp(Pan, -limit, limit);
        }
    }
}
