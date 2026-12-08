# Video - ImGui camera visualizer

`CameraVisualizer` (in `AllenNeuralDynamics.Video.Design`) draws the latest camera image inside any
Bonsai.ImGui visualizer builder (for example an `ImGuiPanel`). Like the other ImGui operators, the
frame tick is its first input and the images (`IplImage`) its second; the images pass through unchanged.

- **Zoom and pan:** scroll to zoom about the cursor, drag to pan, double-click (or **Fit**) to show the whole image.
- **Flip H / Flip V and rotation** (0, 90, 180, 270 degrees clockwise, applied after the flips).
- **Saturation overlay:** pixels at or above `HighThreshold` are painted red, at or below `LowThreshold`
  blue, with `OverlayOpacity`. Thresholds are raw pixel values (255 for 8-bit, 65535 for 16-bit images);
  colour images use their gray level.
- **Status bar:** resolution, pixel format, image rate, zoom, and the value of the pixel under the cursor.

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
