# Video - ImGui camera visualizer

`CameraVisualizer` (in `AllenNeuralDynamics.Video.Design`) draws the latest camera image inside any
Bonsai.ImGui visualizer builder (for example an `ImGuiPanel`). Like the other ImGui operators, the
frame tick is its first input and the images (`IplImage`) its second; the images pass through unchanged.

- **Collapsible settings:** only the camera row (the arrow button and the camera picker, or the name) is always
  shown. The arrow expands the settings below it (flips, rotation, saturation, histogram) and the status bar;
  `ExpandSettings` keeps the state, collapsed by default. `ShowControls = false` hides the camera row too.
- **Zoom and pan:** scroll to zoom about the cursor, drag to pan, double-click (or **Fit**) to show the whole image.
- **Separate window:** the button at the end of the toolbar (a box with an arrow) opens the camera in a floating window you can move and resize, with its own zoom and pan. Click it again, or close the window, to close it.
- **Flip H / Flip V and rotation** (0, 90, 180, 270 degrees clockwise, applied after the flips).
- **Saturation overlay:** pixels at or above `HighThreshold` are painted red, at or below `LowThreshold`
  blue, with `OverlayOpacity`. Thresholds are raw pixel values (255 for 8-bit, 65535 for 16-bit images);
  colour images use their gray level.
- **Status bar:** resolution, pixel format, image rate, zoom, and the value of the pixel under the cursor.
- **Histogram** (toolbar toggle): a floating panel over the image, draggable by its title, with log or linear
  counts, the saturation thresholds marked, and the mean and the exact share of pixels at or above `HighThreshold`
  and at or below `LowThreshold`. Gray images show one histogram, color images B, G and R. It replaces
  `CameraQcVisualizer`; it is computed at most 10 times a second, only while shown.

## Several cameras

The second input can also be a stream of cameras grouped by name: `IGroupedObservable<string, IplImage>`, or
the Spinnaker `CamerasStream` (`IGroupedObservable<string, Timestamped<SpinnakerDataFrame>>`) as is, or Harp-timestamped
images such as webcams (`IGroupedObservable<string, Timestamped<IplImage>>`). A camera picker then appears in the toolbar:

- Only the selected camera is subscribed (like `Switch`): the other cameras are never observed by the UI.
- The selection is saved in the `Camera` property; until that camera appears, the first camera is shown.
- A camera that restarts (a new stream with the same name) is picked up again.
- The output is the images of the selected camera.

This replaces `SpinnakerCameraControllerVisualizer.bonsai`. The view and saturation settings are shared by
all cameras of one visualizer; use one visualizer per camera to keep different thresholds.

The toolbar changes the operator's properties, so the view settings are saved with the workflow.
Supported images: 8 and 16-bit and 32-bit float, with 1, 3 (BGR) or 4 (BGRA) channels; other depths are
converted to 8 bits for display.

## High frame rates

The visualizer is built so that a fast camera (hundreds of frames per second) is never slowed down by it:

- On the camera thread, each image costs one reference store and one counter increment: no copy,
  no lock, no allocation, no queue.
- Only the latest image is kept; earlier ones are released as soon as a newer one arrives.
- At most one image is uploaded to the GPU per UI frame (the latest), so the UI rate, not the camera
  rate, sets the cost. Images in between are skipped on purpose.
- The saturation overlay is a fragment shader on the GPU (as in the previous WinForms visualizer): zero CPU
  work per pixel and no extra buffers. If the shader cannot be built on a machine, a CPU overlay is used instead.

Because the image is not copied, a producer that overwrites one buffer in place can show a partly
updated frame (never a crash). Cameras that deliver a new buffer per frame, such as `AindSpinnakerCapture`, are not affected.
