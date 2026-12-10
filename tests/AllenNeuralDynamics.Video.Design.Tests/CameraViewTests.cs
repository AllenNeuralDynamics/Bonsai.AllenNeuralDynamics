using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Reactive.Subjects;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AllenNeuralDynamics.Core.Design.Tests;
using OpenCV.Net;
using Xunit;

namespace AllenNeuralDynamics.Video.Design.Tests
{
    public class CameraViewTests
    {
        static IplImage Image(int width = 64, int height = 48, IplDepth depth = IplDepth.U8, int channels = 1)
        {
            var image = new IplImage(new Size(width, height), depth, channels);
            image.SetZero();
            return image;
        }

        [Fact]
        public void ReceiveKeepsTheReferenceWithoutCopying()
        {
            using (var view = new CameraVisualizer.CameraView(new CameraVisualizer()))
            {
                var image = Image();
                view.Receive(image);
                Assert.Same(image, view.Latest);
                Assert.Equal(1, view.Received);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference ReceiveAndForget(CameraVisualizer.CameraView view)
        {
            var image = Image();
            view.Receive(image);
            return new WeakReference(image);
        }

        [Fact]
        public void SupersededFramesAreNotRetained()
        {
            using (var view = new CameraVisualizer.CameraView(new CameraVisualizer()))
            {
                var first = ReceiveAndForget(view);
                view.Receive(Image());
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Assert.False(first.IsAlive);
            }
        }

        [Fact]
        public void ReceiveIsCheapAndThreadSafeAtHighRates()
        {
            using (var view = new CameraVisualizer.CameraView(new CameraVisualizer()))
            {
                var frames = new IplImage[16];
                for (int i = 0; i < frames.Length; i++) frames[i] = Image();
                const int perThread = 250000;
                var watch = Stopwatch.StartNew();
                Parallel.For(0, 4, t =>
                {
                    for (int i = 0; i < perThread; i++) view.Receive(frames[i & 15]);
                });
                watch.Stop();
                Assert.Equal(4L * perThread, view.Received);
                Assert.Contains(view.Latest, frames);
                // A million frames in well under a second: far from the per-frame budget at 500 Hz (2 ms).
                Assert.True(watch.Elapsed.TotalSeconds < 1, watch.Elapsed.ToString());
            }
        }

        [Fact]
        public void OperatorPassesImagesThroughAndDrawsHeadless()
        {
            var settings = new CameraVisualizer { ShowSaturation = true, FlipHorizontal = true, Rotation = ImageRotation.Clockwise90, ExpandSettings = true };
            var frames = new Subject<int>();
            var images = new Subject<IplImage>();
            var output = new List<IplImage>();
            using (var gui = new HeadlessImGui())
            using (settings.Process(frames, images).Subscribe(output.Add))
            {
                var image = Image(channels: 3);
                images.OnNext(image);
                // No GL context headless: the view shows its waiting state without errors.
                gui.Frames(3, () => frames.OnNext(0));
                Assert.Same(image, Assert.Single(output));
                Assert.True(settings.FlipHorizontal);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void DrawsThePopOutWindowWithoutErrors()
        {
            using (var gui = new HeadlessImGui())
            using (var view = new CameraVisualizer.CameraView(new CameraVisualizer { Name = "Face", ExpandSettings = true, ShowSaturation = true, ShowHistogram = true }))
            {
                view.Receive(Image());
                view.PoppedOut = true;
                gui.Frames(3, () => view.Draw(true));
                Assert.True(view.PoppedOut);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void PixelReadoutFormatsByDepth()
        {
            var gray = Image();
            gray[2, 3] = new Scalar(200);
            Assert.Equal("200", CameraVisualizer.CameraView.FormatPixel(gray, 3, 2));
            var bgr = Image(channels: 3);
            bgr[0, 0] = new Scalar(1, 2, 3);
            Assert.Equal("B 1  G 2  R 3", CameraVisualizer.CameraView.FormatPixel(bgr, 0, 0));
            Assert.Equal("16-bit mono", CameraVisualizer.CameraView.FormatKind(Image(depth: IplDepth.U16)));
        }
    }

    public class SaturationOverlayTests
    {
        [Fact]
        public void PaintsHighRedAndLowBlue()
        {
            var image = new IplImage(new Size(3, 1), IplDepth.U8, 1);
            image[0, 0] = new Scalar(0);
            image[0, 1] = new Scalar(128);
            image[0, 2] = new Scalar(255);
            using (var overlay = new SaturationOverlay())
            {
                var rgba = overlay.Compute(image, 10, 250, 1f);
                Assert.Equal(new Scalar(0, 0, 255, 255), rgba[0, 0]);   // low: blue, opaque
                Assert.Equal(new Scalar(0, 0, 0, 0), rgba[0, 1]);       // mid: transparent
                Assert.Equal(new Scalar(255, 0, 0, 255), rgba[0, 2]);   // high: red
                Assert.Equal(128, overlay.Compute(image, 10, 250, 0.5f)[0, 2].Val3, 0);
            }
        }

        [Fact]
        public void SixteenBitThresholdsAreRawUnits()
        {
            var image = new IplImage(new Size(2, 1), IplDepth.U16, 1);
            image[0, 0] = new Scalar(60000);
            image[0, 1] = new Scalar(65535);
            using (var overlay = new SaturationOverlay())
            {
                var rgba = overlay.Compute(image, 0, 65000, 1f);
                Assert.Equal(0, rgba[0, 0].Val3);
                Assert.Equal(255, rgba[0, 1].Val0);
            }
        }
    }

    public class ImageViewTransformTests
    {
        static readonly Vector2 ImageSize = new Vector2(200, 100);
        static readonly Vector2 RegionMin = new Vector2(10, 20);
        static readonly Vector2 RegionSize = new Vector2(400, 400);

        [Fact]
        public void FitsPreservingAspectAndCentres()
        {
            var t = new ImageViewTransform();
            t.ImageRect(ImageSize, RegionMin, RegionSize, out var min, out var max);
            Assert.Equal(new Vector2(10, 120), min);
            Assert.Equal(new Vector2(410, 320), max);
        }

        [Fact]
        public void QuarterTurnsSwapTheShownSize()
        {
            var t = new ImageViewTransform { Rotation = ImageRotation.Clockwise90 };
            Assert.Equal(new Vector2(100, 200), t.DisplayedImageSize(ImageSize));
            Assert.Equal(2f, t.Scale(ImageSize, RegionSize));
        }

        [Theory]
        [InlineData(ImageRotation.None, false, false, 0, 0)]
        [InlineData(ImageRotation.Clockwise90, false, false, 1, 0)]   // image top-left shows top-right
        [InlineData(ImageRotation.Rotate180, false, false, 1, 1)]
        [InlineData(ImageRotation.Clockwise270, false, false, 0, 1)]
        [InlineData(ImageRotation.None, true, false, 1, 0)]
        [InlineData(ImageRotation.None, false, true, 0, 1)]
        [InlineData(ImageRotation.Clockwise90, true, false, 1, 1)]    // flip, then rotate
        public void ImageTopLeftLandsWhereExpected(ImageRotation rotation, bool flipH, bool flipV, float u, float v)
        {
            var t = new ImageViewTransform { Rotation = rotation, FlipHorizontal = flipH, FlipVertical = flipV };
            // Find the displayed corner whose texture coordinate is the image top-left.
            t.CornerUVs(out var tl, out var tr, out var br, out var bl);
            var corners = new Dictionary<Vector2, Vector2> { { new Vector2(0, 0), tl }, { new Vector2(1, 0), tr }, { new Vector2(1, 1), br }, { new Vector2(0, 1), bl } };
            var found = default(Vector2?);
            foreach (var corner in corners) if (corner.Value == Vector2.Zero) found = corner.Key;
            Assert.Equal(new Vector2(u, v), found);
        }

        [Fact]
        public void ScreenToPixelRoundTrips()
        {
            var t = new ImageViewTransform { Rotation = ImageRotation.Clockwise90, FlipHorizontal = true };
            Assert.True(t.ScreenToPixel(new Vector2(110 + 1, 20 + 1), ImageSize, RegionMin, RegionSize, out var x, out var y));
            Assert.Equal(199, x);   // flip + cw 90: the displayed top-left is the image bottom-right
            Assert.Equal(99, y);
            Assert.False(t.ScreenToPixel(new Vector2(15, 25), ImageSize, RegionMin, RegionSize, out _, out _));
        }

        [Fact]
        public void ZoomKeepsTheAnchorFixedAndPanIsClamped()
        {
            var t = new ImageViewTransform();
            var anchor = new Vector2(300, 200);
            Assert.True(t.ScreenToPixel(anchor, ImageSize, RegionMin, RegionSize, out var x0, out var y0));
            t.ZoomAt(4f, anchor, ImageSize, RegionMin, RegionSize);
            Assert.True(t.ScreenToPixel(anchor, ImageSize, RegionMin, RegionSize, out var x1, out var y1));
            Assert.Equal(x0, x1);
            Assert.Equal(y0, y1);

            t.PanBy(new Vector2(1e6f, 1e6f), ImageSize, RegionSize);
            t.ImageRect(ImageSize, RegionMin, RegionSize, out var min, out _);
            Assert.Equal(RegionMin.X, min.X, 3);   // dragged as far as it goes: left edge at the region's left edge
            t.Reset();
            Assert.Equal(1f, t.Zoom);
            t.ZoomAt(0.1f, anchor, ImageSize, RegionMin, RegionSize);
            Assert.Equal(1f, t.Zoom);              // never smaller than the fit
        }
    }
}
