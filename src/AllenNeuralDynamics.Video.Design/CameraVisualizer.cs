using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using AllenNeuralDynamics.Core.Design;
using Bonsai.Harp;
using Bonsai.Spinnaker;
using Bonsai;
using Hexa.NET.ImGui;
using OpenCV.Net;
using ImGui = Hexa.NET.ImGui.ImGui;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// Represents an operator that draws the latest camera image on every frame tick, with zoom and
    /// pan, flips and rotation, a saturation overlay and a pixel readout.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source1 is the frame tick of a Bonsai.ImGui visualizer builder (for example an
    /// <c>ImGuiPanel</c>); Source2 is the images. Images can arrive at any rate: at most one is
    /// uploaded to the GPU per UI frame, the latest. The images pass through unchanged.
    /// </para>
    /// <para>
    /// Scroll to zoom about the cursor, drag to pan, double-click to fit. The toolbar changes the
    /// properties of this operator, so the settings are saved with the workflow.
    /// </para>
    /// <para>
    /// The image is not copied: the latest reference is kept until the next UI frame. Producers
    /// that overwrite one buffer in place can show a partly updated frame, never a crash.
    /// </para>
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Draws the latest camera image on every frame tick, with zoom and pan, flips, rotation, a saturation overlay and a pixel readout. Source1 = the frame tick of a Bonsai.ImGui visualizer builder; Source2 = the images. Emits the images unchanged.")]
    public class CameraVisualizer
    {
        /// <summary>Gets or sets the name shown in the toolbar.</summary>
        [Description("The name shown in the toolbar, for example the camera name.")]
        public string Name { get; set; }

        /// <summary>
        /// Gets or sets the camera shown when the input is a stream of cameras (grouped by name).
        /// Changed by the camera picker in the toolbar; empty to show the first camera.
        /// </summary>
        [Description("The camera shown when the input is a stream of cameras grouped by name (for example CamerasStream). Set by the camera picker in the toolbar; empty to show the first camera.")]
        public string Camera { get; set; }

        /// <summary>Gets or sets whether the image is drawn.</summary>
        [Description("Whether the image is drawn.")]
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets whether the toolbar and the status bar are shown.</summary>
        [Description("Whether the toolbar (flips, rotation, saturation) and the status bar are shown.")]
        public bool ShowControls { get; set; } = true;

        /// <summary>Gets or sets whether the image is mirrored left to right.</summary>
        [Category("View")]
        [Description("Whether the image is mirrored left to right.")]
        public bool FlipHorizontal { get; set; }

        /// <summary>Gets or sets whether the image is mirrored top to bottom.</summary>
        [Category("View")]
        [Description("Whether the image is mirrored top to bottom.")]
        public bool FlipVertical { get; set; }

        /// <summary>Gets or sets the clockwise rotation of the image, applied after the flips.</summary>
        [Category("View")]
        [Description("The clockwise rotation of the image, applied after the flips.")]
        public ImageRotation Rotation { get; set; }

        /// <summary>Gets or sets whether the saturation overlay is shown.</summary>
        [Category("Saturation")]
        [Description("Whether pixels at or above HighThreshold are painted red and pixels at or below LowThreshold blue.")]
        public bool ShowSaturation { get; set; }

        /// <summary>Gets or sets the value at or below which pixels are painted blue, in raw pixel units.</summary>
        [Category("Saturation")]
        [Description("Pixels at or below this value are painted blue, in raw pixel units (0 to 255 for 8-bit images). Multi-channel images use their gray level.")]
        public double LowThreshold { get; set; } = 0;

        /// <summary>Gets or sets the value at or above which pixels are painted red, in raw pixel units.</summary>
        [Category("Saturation")]
        [Description("Pixels at or above this value are painted red, in raw pixel units (255 for 8-bit, 65535 for 16-bit images). Multi-channel images use their gray level.")]
        public double HighThreshold { get; set; } = 255;

        /// <summary>Gets or sets the opacity of the saturation overlay, from 0 to 1.</summary>
        [Category("Saturation")]
        [Range(0, 1)]
        [Editor(DesignTypes.SliderEditor, DesignTypes.UITypeEditor)]
        [Description("The opacity of the saturation overlay, from 0 to 1.")]
        public float OverlayOpacity { get; set; } = 0.8f;

        /// <summary>
        /// Draws the latest of <paramref name="images"/> on every notification of
        /// <paramref name="frames"/>.
        /// </summary>
        /// <returns>The images, unchanged.</returns>
        public IObservable<IplImage> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<IplImage> images)
        {
            return Observable.Create<IplImage>(observer =>
            {
                var view = new CameraView(this);
                var imageSubscription = images.Subscribe(
                    image =>
                    {
                        view.Receive(image);
                        observer.OnNext(image);
                    },
                    observer.OnError,
                    observer.OnCompleted);
                return new CompositeDisposable(imageSubscription, DrawOnTick(frames, view, observer.OnError), view);
            });
        }

        /// <summary>
        /// Draws the camera picked in the toolbar from a stream of cameras grouped by name; only
        /// the selected camera is subscribed.
        /// </summary>
        /// <returns>The images of the selected camera.</returns>
        public IObservable<IplImage> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<IGroupedObservable<string, IplImage>> cameras)
        {
            return ProcessCameras(frames, cameras, image => image);
        }

        /// <summary>
        /// Draws the camera picked in the toolbar from a stream of Spinnaker cameras grouped by
        /// name (for example <c>CamerasStream</c>); only the selected camera is subscribed.
        /// </summary>
        /// <returns>The images of the selected camera.</returns>
        public IObservable<IplImage> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<IGroupedObservable<string, Timestamped<SpinnakerDataFrame>>> cameras)
        {
            return ProcessCameras(frames, cameras, frame => frame.Value?.Image);
        }

        IObservable<IplImage> ProcessCameras<TTickSource, TFrame>(IObservable<TTickSource> frames, IObservable<IGroupedObservable<string, TFrame>> cameras, Func<TFrame, IplImage> getImage)
        {
            return Observable.Create<IplImage>(observer =>
            {
                var view = new CameraView(this);
                var selector = new CameraSelector<TFrame>(
                    Camera,
                    frame =>
                    {
                        var image = getImage(frame);
                        if (image == null) return;
                        view.Receive(image);
                        observer.OnNext(image);
                    },
                    observer.OnError,
                    view.Clear);
                view.Picker = new CameraPicker(() => selector.Names, () => selector.Selected, name =>
                {
                    if (!selector.Select(name)) return;
                    Camera = name;
                });
                // The cameras stream usually never completes (a ReplaySubject); the output ends with the selected camera.
                var camerasSubscription = cameras.Subscribe(group => selector.Add(group.Key, group), observer.OnError);
                return new CompositeDisposable(camerasSubscription, selector, DrawOnTick(frames, view, observer.OnError), view);
            });
        }

        IDisposable DrawOnTick<TTickSource>(IObservable<TTickSource> frames, CameraView view, Action<Exception> onError)
        {
            return frames.Subscribe(
                _ =>
                {
                    ImGuiDpi.Apply();
                    view.Draw(Visible);
                },
                onError);
        }

        /// <summary>The camera list and selection, as the toolbar sees them.</summary>
        internal sealed class CameraPicker
        {
            readonly Func<string[]> names;
            readonly Func<string> selected;
            readonly Action<string> select;

            public CameraPicker(Func<string[]> names, Func<string> selected, Action<string> select)
            {
                this.names = names;
                this.selected = selected;
                this.select = select;
            }

            public string[] Names => names();
            public string Selected => selected();
            public void Select(string name) => select(name);
        }

        internal sealed class CameraView : IDisposable
        {
            static readonly string[] RotationLabels = { "0°", "90°", "180°", "270°" };
            static readonly Vector4 Backdrop = new Vector4(0.06f, 0.06f, 0.07f, 1f);

            readonly CameraVisualizer settings;
            readonly ImageViewTransform transform = new ImageViewTransform();
            readonly ImageTexture texture = new ImageTexture();
            readonly ImageTexture overlayTexture = new ImageTexture();
            readonly SaturationOverlay overlay = new SaturationOverlay();
            readonly Stopwatch clock = Stopwatch.StartNew();
            IplImage latest;
            long received;
            long uploaded = -1;
            string overlayKey;
            long overlayFrame = -1;
            double rateStart;
            long rateCount;
            double rate;

            readonly int id = ImGuiWidgets.NewScopeId();

            public CameraView(CameraVisualizer settings)
            {
                this.settings = settings;
            }

            internal ImageViewTransform Transform => transform;

            /// <summary>Gets or sets the camera picker shown in the toolbar, or null for a single image stream.</summary>
            internal CameraPicker Picker { get; set; }

            /// <summary>Forgets the latest image (the camera changed), so the old camera is not shown.</summary>
            public void Clear() => Volatile.Write(ref latest, null);

            /// <summary>Gets the latest image received (the same reference, not a copy).</summary>
            internal IplImage Latest => Volatile.Read(ref latest);

            /// <summary>Gets the number of images received.</summary>
            internal long Received => Interlocked.Read(ref received);

            /// <summary>Stores the latest image. Called from the image thread.</summary>
            public void Receive(IplImage image)
            {
                if (image == null) return;
                Volatile.Write(ref latest, image);
                Interlocked.Increment(ref received);
            }

            /// <summary>Draws the view. Called from the ImGui draw callback.</summary>
            public void Draw(bool visible)
            {
                if (!visible) return;
                // Each view has its own ID scope, so several views in one panel never conflict.
                ImGui.PushID(id);
                try { DrawView(); }
                finally { ImGui.PopID(); }
            }

            void DrawView()
            {
                transform.FlipHorizontal = settings.FlipHorizontal;
                transform.FlipVertical = settings.FlipVertical;
                transform.Rotation = settings.Rotation;

                var image = Volatile.Read(ref latest);
                var count = Received;
                UpdateRate(count);

                if (settings.ShowControls) DrawToolbar(image);

                var statusHeight = settings.ShowControls ? ImGui.GetFrameHeightWithSpacing() : 0f;
                var regionMin = ImGui.GetCursorScreenPos();
                var regionSize = ImGui.GetContentRegionAvail() - new Vector2(0, statusHeight);
                regionSize = Vector2.Max(regionSize, new Vector2(ImGuiDpi.Px(64f), ImGuiDpi.Px(48f)));

                // Upload at most once per UI frame, and only a new image.
                if (image != null && count != uploaded)
                {
                    texture.Upload(image);
                    uploaded = count;
                }
                // The overlay is a shader on the image draw (no per-pixel CPU work); the CPU
                // overlay is only a fallback if the shader cannot be built.
                if (image != null && settings.ShowSaturation && !SaturationShader.IsAvailable) UpdateOverlay(image, count);

                var hoveredPixel = DrawImage(image, regionMin, regionSize, out var px, out var py);
                ImGui.SetCursorScreenPos(new Vector2(regionMin.X, regionMin.Y + regionSize.Y));
                if (settings.ShowControls) DrawStatus(image, hoveredPixel, px, py);
            }

            void UpdateRate(long count)
            {
                var now = clock.Elapsed.TotalSeconds;
                if (now - rateStart >= 1.0)
                {
                    rate = (count - rateCount) / (now - rateStart);
                    rateStart = now;
                    rateCount = count;
                }
            }

            void UpdateOverlay(IplImage image, long count)
            {
                var key = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}", settings.LowThreshold, settings.HighThreshold, settings.OverlayOpacity);
                if (count == overlayFrame && key == overlayKey && overlayTexture.IsValid) return;
                overlayTexture.Upload(overlay.Compute(image, settings.LowThreshold, settings.HighThreshold, settings.OverlayOpacity), rgbaOrder: true);
                overlayFrame = count;
                overlayKey = key;
            }

            void DrawToolbar(IplImage image)
            {
                if (Picker != null) DrawPicker();
                else
                {
                    var name = string.IsNullOrEmpty(settings.Name) ? "Camera" : settings.Name;
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(name);
                }

                // Right-aligned controls with fixed widths, so nothing moves when a value changes.
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var toggle = ImGuiWidgets.FitWidest("Flip H", "Flip V", "Saturation", "Fit") ;
                var segment = ImGuiWidgets.FitWidest(RotationLabels);
                var rotationWidth = 4 * segment + 3 * ImGuiDpi.Px(2f);
                var total = 3 * toggle + rotationWidth + ImGuiWidgets.FitWidest("Fit") + 4 * spacing;
                ImGui.SameLine(Math.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - total));

                var flipH = settings.FlipHorizontal;
                if (Toggle("Flip H", ref flipH, toggle)) settings.FlipHorizontal = flipH;
                ImGuiWidgets.Tooltip("Mirror left to right.");
                ImGui.SameLine();
                var flipV = settings.FlipVertical;
                if (Toggle("Flip V", ref flipV, toggle)) settings.FlipVertical = flipV;
                ImGuiWidgets.Tooltip("Mirror top to bottom.");
                ImGui.SameLine();
                var rotation = (int)settings.Rotation;
                if (ImGuiWidgets.Segmented("##rotation", RotationLabels, ref rotation, segment))
                {
                    settings.Rotation = (ImageRotation)rotation;
                    transform.Reset();
                }
                ImGuiWidgets.Tooltip("Rotate clockwise (after the flips).");
                ImGui.SameLine();
                var saturation = settings.ShowSaturation;
                if (Toggle("Saturation", ref saturation, toggle)) settings.ShowSaturation = saturation;
                ImGuiWidgets.Tooltip("Paint pixels at or above the high threshold red, and at or below the low threshold blue.");
                ImGui.SameLine();
                ImGui.BeginDisabled(transform.Zoom == 1f && transform.Pan == Vector2.Zero);
                if (ImGui.Button("Fit", new Vector2(ImGuiWidgets.FitWidest("Fit"), 0))) transform.Reset();
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip("Show the whole image (or double-click it).");

                if (settings.ShowSaturation) DrawSaturationControls(image);
            }

            void DrawPicker()
            {
                var names = Picker.Names;
                var selected = Picker.Selected;
                // At least a fixed width, so the toolbar does not shift as cameras arrive.
                var width = Math.Max(ImGuiDpi.Px(200f), ImGuiWidgets.FitWidest(names) + ImGui.GetFrameHeight() + ImGuiDpi.Px(8f));
                ImGui.SetNextItemWidth(width);
                if (ImGui.BeginCombo("##picker", selected ?? "Waiting for cameras…"))
                {
                    foreach (var name in names)
                    {
                        if (ImGui.Selectable(name, name == selected)) Picker.Select(name);
                        if (name == selected) ImGui.SetItemDefaultFocus();
                    }
                    ImGui.EndCombo();
                }
                ImGuiWidgets.Tooltip(names.Length == 0 ? "No camera yet." : "The camera to show. Only this camera's frames are received.");
            }

            void DrawSaturationControls(IplImage image)
            {
                var full = image != null ? SaturationOverlay.FullScale(image.Depth) : byte.MaxValue;
                var integer = image == null || image.Depth != IplDepth.F32;
                var width = ImGuiDpi.Px(150f);
                var format = integer ? "%.0f" : "%.3f";
                var step = integer ? 1.0 : 0.001;

                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(new Vector4(0.45f, 0.6f, 1f, 1f), "Low");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(width);
                var low = settings.LowThreshold;
                if (ImGui.InputDouble("##low", ref low, step, step * 10, format)) settings.LowThreshold = Math.Max(0, Math.Min(full, low));
                ImGuiWidgets.Tooltip("Pixels at or below this value are painted blue.");
                ImGui.SameLine(0, ImGuiDpi.Px(16f));
                ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), "High");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(width);
                var high = settings.HighThreshold;
                if (ImGui.InputDouble("##high", ref high, step, step * 10, format)) settings.HighThreshold = Math.Max(0, Math.Min(full, high));
                ImGuiWidgets.Tooltip("Pixels at or above this value are painted red.");
                ImGui.SameLine(0, ImGuiDpi.Px(16f));
                ImGui.TextColored(ImGuiWidgets.Muted, "Opacity");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(ImGuiDpi.Px(110f));
                var opacity = settings.OverlayOpacity;
                if (ImGui.SliderFloat("##opacity", ref opacity, 0f, 1f, "%.2f")) settings.OverlayOpacity = opacity;
            }

            bool DrawImage(IplImage image, Vector2 regionMin, Vector2 regionSize, out int px, out int py)
            {
                px = py = -1;
                ImGui.SetCursorScreenPos(regionMin);
                ImGui.InvisibleButton("##image", regionSize, ImGuiButtonFlags.MouseButtonLeft);
                var hovered = ImGui.IsItemHovered();
                var active = ImGui.IsItemActive();
                var io = ImGui.GetIO();

                var draw = ImGui.GetWindowDrawList();
                var regionMax = regionMin + regionSize;
                draw.AddRectFilled(regionMin, regionMax, ImGui.ColorConvertFloat4ToU32(Backdrop), ImGuiDpi.Px(6f));

                if (image == null || !texture.IsValid)
                {
                    var text = "Waiting for images…";
                    var size = ImGui.CalcTextSize(text);
                    draw.AddText(regionMin + (regionSize - size) / 2, ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted), text);
                    return false;
                }

                var imageSize = texture.Size;
                if (hovered && io.MouseWheel != 0)
                {
                    transform.ZoomAt((float)Math.Pow(1.2, io.MouseWheel), io.MousePos, imageSize, regionMin, regionSize);
                }
                if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
                {
                    transform.PanBy(io.MouseDelta, imageSize, regionSize);
                }
                if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) transform.Reset();
                if (hovered) ImGui.SetMouseCursor(active ? ImGuiMouseCursor.ResizeAll : ImGuiMouseCursor.Hand);

                transform.ImageRect(imageSize, regionMin, regionSize, out var min, out var max);
                transform.CornerUVs(out var uvTL, out var uvTR, out var uvBR, out var uvBL);
                var white = ImGui.ColorConvertFloat4ToU32(Vector4.One);
                draw.PushClipRect(regionMin, regionMax, true);
                var tl = min;
                var tr = new Vector2(max.X, min.Y);
                var br = max;
                var bl = new Vector2(min.X, max.Y);
                if (settings.ShowSaturation && SaturationShader.IsAvailable)
                {
                    var parameters = SaturationShader.Normalize(settings.LowThreshold, settings.HighThreshold, settings.OverlayOpacity,
                        SaturationOverlay.FullScale(image.Depth), integer: image.Depth != IplDepth.F32);
                    SaturationShader.AddImageQuad(draw, texture.Reference, parameters, tl, tr, br, bl, uvTL, uvTR, uvBR, uvBL, white);
                }
                else
                {
                    draw.AddImageQuad(texture.Reference, tl, tr, br, bl, uvTL, uvTR, uvBR, uvBL, white);
                    if (settings.ShowSaturation && overlayTexture.IsValid)
                    {
                        draw.AddImageQuad(overlayTexture.Reference, tl, tr, br, bl, uvTL, uvTR, uvBR, uvBL, white);
                    }
                }
                draw.PopClipRect();

                return hovered && transform.ScreenToPixel(io.MousePos, imageSize, regionMin, regionSize, out px, out py);
            }

            void DrawStatus(IplImage image, bool hoveredPixel, int px, int py)
            {
                ImGui.Dummy(new Vector2(0, ImGui.GetStyle().ItemSpacing.Y / 2));
                if (image == null)
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, "No image");
                    return;
                }
                var info = string.Format(CultureInfo.InvariantCulture, "{0} × {1}   {2}   {3,5:F1} fps   {4,4:F0}%",
                    image.Width, image.Height, FormatKind(image), rate, transform.Zoom * 100);
                // Unformatted: the zoom ends with "%", which TextColored would drop.
                ImGuiWidgets.ColoredText(ImGuiWidgets.Muted, info);

                // The readout keeps its place (right-aligned, fixed width) as the cursor moves.
                var readoutWidth = ImGui.CalcTextSize("x 00000  y 00000   000000, 000000, 000000").X;
                ImGui.SameLine(Math.Max(ImGui.GetCursorPosX(), ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X - readoutWidth));
                if (hoveredPixel && px < image.Width && py < image.Height)
                {
                    ImGui.TextUnformatted(string.Format(CultureInfo.InvariantCulture, "x {0}  y {1}   {2}", px, py, FormatPixel(image, px, py)));
                }
                else
                {
                    ImGui.TextColored(ImGuiWidgets.Muted, "Scroll to zoom, drag to pan");
                }
            }

            internal static string FormatKind(IplImage image)
            {
                var bits = image.Depth == IplDepth.F32 ? "32F" : image.Depth == IplDepth.U16 ? "16-bit" : image.Depth == IplDepth.U8 ? "8-bit" : image.Depth.ToString();
                var channels = image.Channels == 1 ? "mono" : image.Channels == 3 ? "BGR" : image.Channels == 4 ? "BGRA" : image.Channels + " ch";
                return bits + " " + channels;
            }

            internal static string FormatPixel(IplImage image, int x, int y)
            {
                var value = image[y, x];
                var format = image.Depth == IplDepth.F32 || image.Depth == IplDepth.F64 ? "0.###" : "0";
                switch (image.Channels)
                {
                    case 1: return value.Val0.ToString(format, CultureInfo.InvariantCulture);
                    case 3: return string.Format(CultureInfo.InvariantCulture, "B {0}  G {1}  R {2}", value.Val0.ToString(format, CultureInfo.InvariantCulture), value.Val1.ToString(format, CultureInfo.InvariantCulture), value.Val2.ToString(format, CultureInfo.InvariantCulture));
                    default: return string.Format(CultureInfo.InvariantCulture, "{0}, {1}, {2}, {3}", value.Val0, value.Val1, value.Val2, value.Val3);
                }
            }

            static bool Toggle(string label, ref bool value, float width)
            {
                var clicked = value
                    ? ImGuiWidgets.ColoredButton(label, ImGuiWidgets.Primary, new Vector2(width, 0))
                    : ImGui.Button(label, new Vector2(width, 0));
                if (clicked) value = !value;
                return clicked;
            }

            public void Dispose()
            {
                texture.Dispose();
                overlayTexture.Dispose();
                overlay.Dispose();
            }
        }
    }
}
