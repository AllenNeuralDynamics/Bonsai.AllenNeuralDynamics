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

        /// <summary>Gets or sets whether the controls (camera picker, settings and status bar) are shown at all.</summary>
        [Description("Whether the controls (camera picker, settings and status bar) are shown at all.")]
        public bool ShowControls { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the settings (flips, rotation, saturation, histogram) and the status bar are
        /// expanded under the camera row. The view's arrow button toggles it.
        /// </summary>
        [Category("View")]
        [Description("Whether the settings (flips, rotation, saturation, histogram) and the status bar are expanded under the camera row.")]
        public bool ExpandSettings { get; set; }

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

        /// <summary>Gets or sets whether the floating histogram is shown over the image.</summary>
        [Category("Histogram")]
        [Description("Whether the floating histogram (with mean and saturated pixel shares) is shown over the image.")]
        public bool ShowHistogram { get; set; }

        /// <summary>Gets or sets whether the histogram counts use a log scale.</summary>
        [Category("Histogram")]
        [Description("Whether the histogram counts use a log scale, which shows small peaks (for example a few saturated pixels).")]
        public bool HistogramLogScale { get; set; } = true;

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

        /// <summary>
        /// Draws the camera picked in the toolbar from a stream of Harp-timestamped cameras grouped
        /// by name (for example webcams from <c>VideoCaptureDevice</c> + <c>CreateTimestamped</c>);
        /// only the selected camera is subscribed.
        /// </summary>
        /// <returns>The images of the selected camera.</returns>
        public IObservable<IplImage> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<IGroupedObservable<string, Timestamped<IplImage>>> cameras)
        {
            return ProcessCameras(frames, cameras, frame => frame.Value);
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
                var applied = Camera;
                view.Picker = new CameraPicker(() => selector.Names, () => selector.Selected, name =>
                {
                    if (!selector.Select(name)) return;
                    Camera = applied = name;
                });
                // Camera can change while running (the picker, or a PropertyMapping from a schema that
                // arrives later): switch to it now if it is there, or as soon as it shows up.
                frames = frames.Do(_ =>
                {
                    var wanted = Camera;
                    if (wanted == applied) return;
                    applied = wanted;
                    selector.Prefer(wanted);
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
            readonly ImageViewTransform popTransform = new ImageViewTransform();
            ImageViewTransform current;
            bool popOpen;
            readonly ImageTexture texture = new ImageTexture();
            readonly ImageTexture overlayTexture = new ImageTexture();
            readonly SaturationOverlay overlay = new SaturationOverlay();
            readonly ImageHistogram histogram = new ImageHistogram();
            long histogramFrame = -1;
            double histogramTime = double.NegativeInfinity;
            bool hasHistogram;
            Vector2 panelOffset = new Vector2(float.NaN, float.NaN);
            Vector2 panelMin;
            Vector2 panelMax;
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
                current = transform;
            }

            internal ImageViewTransform Transform => transform;

            /// <summary>Gets or sets whether the view is also shown in its own floating window.</summary>
            internal bool PoppedOut
            {
                get => popOpen;
                set => popOpen = value;
            }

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
                foreach (var t in new[] { transform, popTransform })
                {
                    t.FlipHorizontal = settings.FlipHorizontal;
                    t.FlipVertical = settings.FlipVertical;
                    t.Rotation = settings.Rotation;
                }

                var image = Volatile.Read(ref latest);
                var count = Received;
                UpdateRate(count);

                // Upload at most once per UI frame, and only a new image; both views share the texture.
                if (image != null && count != uploaded)
                {
                    texture.Upload(image);
                    uploaded = count;
                }
                // The overlay is a shader on the image draw (no per-pixel CPU work); the CPU
                // overlay is only a fallback if the shader cannot be built.
                if (image != null && settings.ShowSaturation && !SaturationShader.IsAvailable) UpdateOverlay(image, count);

                DrawContent(image, transform, popOut: false);
                DrawPopOutWindow(image);
            }

            /// <summary>
            /// Draws the toolbar, image and status bar into the current window, with the given view
            /// (each window has its own zoom and pan; the settings are shared).
            /// </summary>
            void DrawContent(IplImage image, ImageViewTransform view, bool popOut)
            {
                current = view;
                if (settings.ShowControls) DrawToolbar(image, popOut);

                var showStatus = settings.ShowControls && settings.ExpandSettings;
                var statusHeight = showStatus ? ImGui.GetFrameHeightWithSpacing() : 0f;
                var regionMin = ImGui.GetCursorScreenPos();
                var regionSize = ImGui.GetContentRegionAvail() - new Vector2(0, statusHeight);
                regionSize = Vector2.Max(regionSize, new Vector2(ImGuiDpi.Px(64f), ImGuiDpi.Px(48f)));

                var hoveredPixel = DrawImage(image, regionMin, regionSize, view, true, out var px, out var py);
                ImGui.SetCursorScreenPos(new Vector2(regionMin.X, regionMin.Y + regionSize.Y));
                if (showStatus) DrawStatus(image, hoveredPixel, px, py);
            }

            string Title()
            {
                var name = Picker != null ? Picker.Selected : settings.Name;
                return string.IsNullOrEmpty(name) ? "Camera" : name;
            }

            void DrawPopOutWindow(IplImage image)
            {
                if (!popOpen) return;
                // A normal window: resizable, movable, with the same controls and its own zoom and pan.
                ImGui.SetNextWindowSize(new Vector2(ImGuiDpi.Px(640f), ImGuiDpi.Px(560f)), ImGuiCond.Appearing);
                var open = true;
                // Window names are global; the scope id keeps several views apart and the title can change with the camera.
                if (ImGui.Begin(Title() + "###CameraPopOut" + id, ref open, ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                {
                    DrawContent(image, popTransform, popOut: true);
                }
                ImGui.End();
                current = transform;
                if (!open) popOpen = false;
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

            void DrawToolbar(IplImage image, bool popOut)
            {
                // The view can be narrow (for example a table cell): measure from where the line starts.
                var lineStart = ImGui.GetCursorPosX();
                var lineWidth = ImGui.GetContentRegionAvail().X;
                // Always shown: the settings toggle, then the camera picker (or name) across the rest of the row.
                var expanded = settings.ExpandSettings;
                if (ImGui.ArrowButton("##settings", expanded ? ImGuiDir.Down : ImGuiDir.Right)) settings.ExpandSettings = expanded = !expanded;
                ImGuiWidgets.Tooltip(expanded ? "Hide the settings." : "Show the settings (flips, rotation, saturation, histogram).");
                ImGui.SameLine();
                // The pop-out button takes the end of the row.
                var popWidth = popOut ? 0f : ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
                var rowRest = lineStart + lineWidth - ImGui.GetCursorPosX() - popWidth;
                if (Picker != null) DrawPicker(rowRest);
                else
                {
                    var name = string.IsNullOrEmpty(settings.Name) ? "Camera" : settings.Name;
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(name);
                }
                // SameLine(x) counts from the table column start; SetCursorPosX counts from the window, like lineStart.
                // The separate window closes with its own ×, so it has no pop-out button.
                if (!popOut)
                {
                    ImGui.SameLine();
                    ImGui.SetCursorPosX(lineStart + lineWidth - ImGui.GetFrameHeight());
                    if (ImGuiWidgets.PopOutButton("##popout", popOpen))
                    {
                        popOpen = !popOpen;
                        if (popOpen) popTransform.Reset();
                    }
                    ImGuiWidgets.Tooltip(popOpen ? "Close the separate window." : "Open in a separate window with the same controls, which you can resize, zoom and pan.");
                }
                if (!expanded) return;

                // Fixed widths, so nothing moves when a value changes.
                var spacing = ImGui.GetStyle().ItemSpacing.X;
                var toggle = ImGuiWidgets.FitWidest("Flip H", "Flip V", "Saturation", "Histogram", "Fit");
                var segment = ImGuiWidgets.FitWidest(RotationLabels);
                var overlayWidth = 2 * toggle + ImGuiWidgets.FitWidest("Fit") + 2 * spacing;  // Saturation, Histogram, Fit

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
                    popTransform.Reset();
                }
                ImGuiWidgets.Tooltip("Rotate clockwise (after the flips).");
                // The overlay group follows on the same line when it fits, otherwise on the next one.
                ImGui.SameLine();
                if (ImGui.GetCursorPosX() + overlayWidth > lineStart + lineWidth) ImGui.NewLine();
                var saturation = settings.ShowSaturation;
                if (Toggle("Saturation", ref saturation, toggle)) settings.ShowSaturation = saturation;
                ImGuiWidgets.Tooltip("Paint pixels at or above the high threshold red, and at or below the low threshold blue.");
                ImGui.SameLine();
                var showHistogram = settings.ShowHistogram;
                if (Toggle("Histogram", ref showHistogram, toggle)) settings.ShowHistogram = showHistogram;
                ImGuiWidgets.Tooltip("Show a floating histogram over the image, with the mean and the share of saturated pixels.");
                ImGui.SameLine();
                ImGui.BeginDisabled(current.Zoom == 1f && current.Pan == Vector2.Zero);
                if (ImGui.Button("Fit", new Vector2(ImGuiWidgets.FitWidest("Fit"), 0))) current.Reset();
                ImGui.EndDisabled();
                ImGuiWidgets.Tooltip("Show the whole image (or double-click it).");

                if (settings.ShowSaturation) DrawSaturationControls(image);
            }

            void DrawPicker(float available)
            {
                var names = Picker.Names;
                var selected = Picker.Selected;
                // At least a fixed width, so the toolbar does not shift as cameras arrive.
                // The whole rest of the row: the picker is the one control that is always there.
                var width = Math.Max(ImGuiDpi.Px(64f), available);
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

                var lineRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
                var gap = ImGuiDpi.Px(16f);
                var labelGap = ImGui.GetStyle().ItemSpacing.X;
                // Each group (label + field) stays together and wraps to a new line when it does not fit.
                void NextGroup(string label, float fieldWidth)
                {
                    var groupWidth = ImGui.CalcTextSize(label).X + labelGap + fieldWidth;
                    ImGui.SameLine(0, gap);
                    if (ImGui.GetCursorPosX() + groupWidth > lineRight) ImGui.NewLine();
                    ImGui.AlignTextToFramePadding();
                }

                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(new Vector4(0.45f, 0.6f, 1f, 1f), "Low");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(width);
                var low = settings.LowThreshold;
                if (ImGui.InputDouble("##low", ref low, step, step * 10, format)) settings.LowThreshold = Math.Max(0, Math.Min(full, low));
                ImGuiWidgets.Tooltip("Pixels at or below this value are painted blue.");
                NextGroup("High", width);
                ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), "High");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(width);
                var high = settings.HighThreshold;
                if (ImGui.InputDouble("##high", ref high, step, step * 10, format)) settings.HighThreshold = Math.Max(0, Math.Min(full, high));
                ImGuiWidgets.Tooltip("Pixels at or above this value are painted red.");
                NextGroup("Opacity", ImGuiDpi.Px(110f));
                ImGui.TextColored(ImGuiWidgets.Muted, "Opacity");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(ImGuiDpi.Px(110f));
                var opacity = settings.OverlayOpacity;
                if (ImGui.SliderFloat("##opacity", ref opacity, 0f, 1f, "%.2f")) settings.OverlayOpacity = opacity;
            }

            bool DrawImage(IplImage image, Vector2 regionMin, Vector2 regionSize, ImageViewTransform transform, bool withHistogram, out int px, out int py)
            {
                px = py = -1;
                ImGui.SetCursorScreenPos(regionMin);
                // The histogram panel is drawn over the image: let its items take the mouse.
                ImGui.SetNextItemAllowOverlap();
                ImGui.InvisibleButton("##image", regionSize, ImGuiButtonFlags.MouseButtonLeft);
                var io = ImGui.GetIO();
                var panelShown = withHistogram && settings.ShowHistogram && image != null && texture.IsValid;
                var overPanel = panelShown && io.MousePos.X >= panelMin.X && io.MousePos.Y >= panelMin.Y && io.MousePos.X < panelMax.X && io.MousePos.Y < panelMax.Y;
                var active = ImGui.IsItemActive();
                var hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenOverlappedByItem) && !overPanel;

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

                var overPixel = hovered && transform.ScreenToPixel(io.MousePos, imageSize, regionMin, regionSize, out px, out py);
                if (panelShown) DrawHistogramPanel(image, regionMin, regionSize);
                return overPixel;
            }

            void UpdateHistogram(IplImage image, long count)
            {
                // At most 10 times a second, and only for a new image: cheap even for fast cameras.
                var now = clock.Elapsed.TotalSeconds;
                if (count == histogramFrame || now - histogramTime < 0.1) return;
                hasHistogram = histogram.Compute(image, settings.LowThreshold, settings.HighThreshold);
                histogramFrame = count;
                histogramTime = now;
            }

            void DrawHistogramPanel(IplImage image, Vector2 regionMin, Vector2 regionSize)
            {
                UpdateHistogram(image, Received);
                var io = ImGui.GetIO();
                var draw = ImGui.GetWindowDrawList();
                var margin = ImGuiDpi.Px(10f);
                var pad = ImGuiDpi.Px(8f);
                var width = Math.Max(ImGuiDpi.Px(240f), Math.Min(ImGuiDpi.Px(420f), regionSize.X * 0.35f));
                var lineHeight = ImGui.GetTextLineHeight();
                var height = width * 0.5f + 2 * lineHeight + 3 * pad;
                var size = new Vector2(Math.Min(width, regionSize.X - 2 * margin), Math.Min(height, regionSize.Y - 2 * margin));
                if (size.X < ImGuiDpi.Px(120f) || size.Y < ImGuiDpi.Px(80f)) return;

                // Anchored to the top-right corner of the image area until moved.
                if (float.IsNaN(panelOffset.X)) panelOffset = new Vector2(-margin - size.X, margin);
                var regionMax = regionMin + regionSize;
                var pos = new Vector2(regionMax.X + panelOffset.X, regionMin.Y + panelOffset.Y);
                pos = Vector2.Clamp(pos, regionMin, Vector2.Max(regionMin, regionMax - size));
                panelMin = pos;
                panelMax = pos + size;

                ImGui.PushID("histogram");
                draw.AddRectFilled(panelMin, panelMax, ImGui.ColorConvertFloat4ToU32(new Vector4(0.08f, 0.085f, 0.1f, 0.9f)), ImGuiDpi.Px(8f));
                draw.AddRect(panelMin, panelMax, ImGuiWidgets.WithAlpha(ImGuiWidgets.Muted, 0.25f), ImGuiDpi.Px(8f));

                // Header: drag handle, scale toggle and close button, all fixed sizes.
                var buttonHeight = ImGui.GetFrameHeight();
                var close = buttonHeight;
                var scale = ImGuiWidgets.FitWidest("Linear", "Log");
                var header = new Vector2(size.X - 2 * pad - close - scale - ImGuiDpi.Px(4f), buttonHeight);
                ImGui.SetCursorScreenPos(pos + new Vector2(pad, pad));
                ImGui.InvisibleButton("##drag", Vector2.Max(header, new Vector2(1, 1)));
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
                {
                    var moved = Vector2.Clamp(pos + io.MouseDelta, regionMin, Vector2.Max(regionMin, regionMax - size));
                    panelOffset = new Vector2(moved.X - regionMax.X, moved.Y - regionMin.Y);
                }
                if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
                draw.AddText(pos + new Vector2(pad, pad + (buttonHeight - lineHeight) / 2), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted), "Histogram");

                ImGui.SetCursorScreenPos(new Vector2(panelMax.X - pad - close - ImGuiDpi.Px(4f) - scale, pos.Y + pad));
                if (ImGui.Button(settings.HistogramLogScale ? "Log##scale" : "Linear##scale", new Vector2(scale, buttonHeight))) settings.HistogramLogScale = !settings.HistogramLogScale;
                ImGuiWidgets.Tooltip("Switch between log and linear counts.");
                ImGui.SetCursorScreenPos(new Vector2(panelMax.X - pad - close, pos.Y + pad));
                if (ImGui.Button("×##close", new Vector2(close, buttonHeight))) settings.ShowHistogram = false;
                ImGuiWidgets.Tooltip("Hide the histogram.");

                var plotMin = new Vector2(pos.X + pad, pos.Y + 2 * pad + buttonHeight);
                var plotMax = new Vector2(panelMax.X - pad, panelMax.Y - 2 * pad - lineHeight);
                if (hasHistogram && plotMax.Y > plotMin.Y) DrawHistogram(draw, image, plotMin, plotMax);

                var readout = !hasHistogram
                    ? "No histogram for this pixel format"
                    : string.Format(CultureInfo.InvariantCulture, "mean {0}   ≥ high {1:0.00}%   ≤ low {2:0.00}%",
                        FormatLevel(histogram.Mean, image.Depth), histogram.HighFraction * 100, histogram.LowFraction * 100);
                draw.AddText(new Vector2(pos.X + pad, panelMax.Y - pad - lineHeight), ImGui.ColorConvertFloat4ToU32(ImGuiWidgets.Muted), readout);
                if (hasHistogram && histogram.Channels == 3)
                {
                    // Legend, so a color image reads as three curves even when they coincide.
                    var x = panelMax.X - pad;
                    for (int c = 2; c >= 0; c--)
                    {
                        var label = ChannelLabels[c];
                        x -= ImGui.CalcTextSize(label).X + (c < 2 ? ImGuiDpi.Px(6f) : 0);
                        draw.AddText(new Vector2(x, panelMax.Y - pad - lineHeight), ImGui.ColorConvertFloat4ToU32(ChannelColors[c]), label);
                    }
                }
                ImGui.PopID();
            }

            static readonly Vector4[] ChannelColors = { new Vector4(0.35f, 0.55f, 1f, 1f), new Vector4(0.35f, 0.9f, 0.45f, 1f), new Vector4(1f, 0.4f, 0.4f, 1f) };
            static readonly string[] ChannelLabels = { "B", "G", "R" };

            void DrawHistogram(ImDrawListPtr draw, IplImage image, Vector2 min, Vector2 max)
            {
                var plot = max - min;
                draw.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.04f, 0.04f, 0.05f, 1f)), ImGuiDpi.Px(4f));
                var peak = histogram.Peak;
                if (peak <= 0) return;
                var log = settings.HistogramLogScale;
                var logPeak = Math.Log10(1 + peak);
                var binWidth = plot.X / ImageHistogram.Bins;
                Func<float, float> heightOf = count => (float)(log ? Math.Log10(1 + count) / logPeak : count / peak) * plot.Y;

                if (histogram.Channels == 1)
                {
                    var color = ImGuiWidgets.WithAlpha(new Vector4(0.85f, 0.87f, 0.9f, 1f), 0.85f);
                    var counts = histogram.Counts(0);
                    for (int i = 0; i < ImageHistogram.Bins; i++)
                    {
                        var h = heightOf(counts[i]);
                        if (h <= 0) continue;
                        draw.AddRectFilled(new Vector2(min.X + i * binWidth, max.Y - h), new Vector2(min.X + (i + 1) * binWidth, max.Y), color);
                    }
                }
                else
                {
                    // B, G, R as lines.
                    for (int c = 0; c < 3; c++)
                    {
                        var counts = histogram.Counts(c);
                        // Translucent, so channels with the same counts blend rather than hide each other.
                        var color = ImGuiWidgets.WithAlpha(ChannelColors[c], 0.6f);
                        var previous = new Vector2(min.X + binWidth / 2, max.Y - heightOf(counts[0]));
                        for (int i = 1; i < ImageHistogram.Bins; i++)
                        {
                            var point = new Vector2(min.X + (i + 0.5f) * binWidth, max.Y - heightOf(counts[i]));
                            draw.AddLine(previous, point, color, ImGuiDpi.Px(1.25f));
                            previous = point;
                        }
                    }
                }

                // The saturation thresholds, as on the image.
                var lowX = min.X + (ImageHistogram.BinOf(settings.LowThreshold, image.Depth) + 0.5f) * binWidth;
                var highX = min.X + (ImageHistogram.BinOf(settings.HighThreshold, image.Depth) + 0.5f) * binWidth;
                draw.AddLine(new Vector2(lowX, min.Y), new Vector2(lowX, max.Y), ImGuiWidgets.WithAlpha(new Vector4(0.45f, 0.6f, 1f, 1f), 0.8f), ImGuiDpi.Px(1f));
                draw.AddLine(new Vector2(highX, min.Y), new Vector2(highX, max.Y), ImGuiWidgets.WithAlpha(new Vector4(1f, 0.45f, 0.45f, 1f), 0.8f), ImGuiDpi.Px(1f));
            }

            static string FormatLevel(double value, IplDepth depth)
            {
                return value.ToString(depth == IplDepth.F32 ? "0.000" : "0.0", CultureInfo.InvariantCulture);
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
                    image.Width, image.Height, FormatKind(image), rate, current.Zoom * 100);
                var hovering = hoveredPixel && px < image.Width && py < image.Height;
                var readout = hovering
                    ? string.Format(CultureInfo.InvariantCulture, "x {0}  y {1}   {2}", px, py, FormatPixel(image, px, py))
                    : "Scroll to zoom, drag to pan";

                // Measured against this view's own width (it can be a table cell, not the whole window).
                var lineStart = ImGui.GetCursorPosX();
                var lineRight = lineStart + ImGui.GetContentRegionAvail().X;
                // The readout keeps its place (right-aligned, fixed width) as the cursor moves.
                var readoutWidth = ImGui.CalcTextSize("x 00000  y 00000   000000, 000000, 000000").X;
                var infoWidth = ImGui.CalcTextSize(info).X;
                if (lineStart + infoWidth + ImGui.GetStyle().ItemSpacing.X + readoutWidth <= lineRight)
                {
                    // Unformatted: the zoom ends with "%", which TextColored would drop.
                    ImGuiWidgets.ColoredText(ImGuiWidgets.Muted, info);
                    ImGui.SameLine(lineRight - readoutWidth);
                    if (hovering) ImGui.TextUnformatted(readout);
                    else ImGuiWidgets.ColoredText(ImGuiWidgets.Muted, readout);
                }
                else if (hovering)
                {
                    // Narrow: one line, the pixel value while hovering, the image info otherwise.
                    ImGui.TextUnformatted(readout);
                }
                else
                {
                    ImGuiWidgets.ColoredText(ImGuiWidgets.Muted, info);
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
