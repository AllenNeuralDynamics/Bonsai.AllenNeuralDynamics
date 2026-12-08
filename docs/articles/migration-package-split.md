# Migration guide: package split

Camera, rendering and manipulator UI code moved out of `AllenNeuralDynamics.Core`,
`AllenNeuralDynamics.Core.Design` and `AllenNeuralDynamics.AindManipulator` into new packages.
This is a breaking change: workflows and code that use the moved items must be updated.

| New package | Contains |
|---|---|
| `AllenNeuralDynamics.Video` | Camera acquisition and video logging |
| `AllenNeuralDynamics.Video.Design` | Camera visualizers |
| `AllenNeuralDynamics.Rendering` | Display calibration and rendering workflows (BonVision) |
| `AllenNeuralDynamics.AindManipulator.Design` | Manipulator user interface |

## How to migrate

1. Install the new packages you need (table above) in the Bonsai environment (`.bonsai/Bonsai.config`)
   and, for C# extensions, in the `.csproj`.
2. Apply the replacements below to every `.bonsai` file. They are literal text replacements.
3. Apply the C# replacements to `.cs` files.
4. Open each changed workflow in Bonsai once to confirm it loads.

The replacements only touch the moved items. Everything else in `AllenNeuralDynamics.Core` and
`AllenNeuralDynamics.Core.Design` keeps its name.

## Workflow replacements (`.bonsai`)

### Included workflows and shaders

Replace the left column with the right column wherever it appears (`IncludeWorkflow Path="..."`,
shader names, etc.).

| Old | New |
|---|---|
| `AllenNeuralDynamics.Core:GenerateSpinnakerLoggingPath.bonsai` | `AllenNeuralDynamics.Video:GenerateSpinnakerLoggingPath.bonsai` |
| `AllenNeuralDynamics.Core:LogSpinnakerFfmpeg.bonsai` | `AllenNeuralDynamics.Video:LogSpinnakerFfmpeg.bonsai` |
| `AllenNeuralDynamics.Core:LogSpinnakerOpenCv.bonsai` | `AllenNeuralDynamics.Video:LogSpinnakerOpenCv.bonsai` |
| `AllenNeuralDynamics.Core:DisplayCalibration.bonsai` | `AllenNeuralDynamics.Rendering:DisplayCalibration.bonsai` |
| `AllenNeuralDynamics.Core:DisplayColorAdjustments.bonsai` | `AllenNeuralDynamics.Rendering:DisplayColorAdjustments.bonsai` |
| `AllenNeuralDynamics.Core:DisplaySynchQuad.bonsai` | `AllenNeuralDynamics.Rendering:DisplaySynchQuad.bonsai` |
| `AllenNeuralDynamics.Core:DrawScaledTexturedModel.bonsai` | `AllenNeuralDynamics.Rendering:DrawScaledTexturedModel.bonsai` |
| `AllenNeuralDynamics.Core:LoadTextureBank.bonsai` | `AllenNeuralDynamics.Rendering:LoadTextureBank.bonsai` |
| `AllenNeuralDynamics.Core:RenderLoop.bonsai` | `AllenNeuralDynamics.Rendering:RenderLoop.bonsai` |
| `AllenNeuralDynamics.Core:RenderResources.bonsai` | `AllenNeuralDynamics.Rendering:RenderResources.bonsai` |
| `AllenNeuralDynamics.Core:Shaders.DisplayColorAdjustments.frag` | `AllenNeuralDynamics.Rendering:Shaders.DisplayColorAdjustments.frag` |
| `AllenNeuralDynamics.Core:Shaders.ScaledTexturedModel.frag` | `AllenNeuralDynamics.Rendering:Shaders.ScaledTexturedModel.frag` |
| `AllenNeuralDynamics.Core.Design:CameraQcVisualizer.bonsai` | Removed. Use `CameraVisualizer` with **Histogram** on; the reference-image blend is gone. |
| `AllenNeuralDynamics.Core.Design:SpinnakerCameraControllerVisualizer.bonsai` | Removed. Connect `CamerasStream` to `CameraVisualizer` (it has a camera picker). |
| `AllenNeuralDynamics.AindManipulator:AindManipulatorGui.bonsai` | Removed. Use `CreateManipulatorChannel` + `ConnectManipulatorChannel` + `AindManipulatorVisualizer` (see [AindManipulator](aind-manipulator.md)). |

### Operators and visualizers (XML namespaces)

Workflows refer to types through an XML namespace declared on the root element, for example
`xmlns:p1="clr-namespace:AllenNeuralDynamics.Core;assembly=AllenNeuralDynamics.Core"`, and then use
the prefix (`p1:FfmpegVideoWriter`). The prefix is also used for the type's properties
(`<p1:FrameRate>`).

| Type | Old namespace;assembly | New namespace;assembly |
|---|---|---|
| `AindSpinnakerCapture` | `AllenNeuralDynamics.Core;assembly=AllenNeuralDynamics.Core` | `AllenNeuralDynamics.Video;assembly=AllenNeuralDynamics.Video` |
| `FfmpegVideoWriter` | `AllenNeuralDynamics.Core;assembly=AllenNeuralDynamics.Core` | `AllenNeuralDynamics.Video;assembly=AllenNeuralDynamics.Video` |
| `AddImageWeighted` | `AllenNeuralDynamics.Core.Design;assembly=AllenNeuralDynamics.Core.Design` | Removed (the reference-image blend of the QC view is gone). |
| `IplImageRotateVisualizer` | `AllenNeuralDynamics.Core.Design;assembly=AllenNeuralDynamics.Core.Design` | Removed. Use `CameraVisualizer` (see [Video - ImGui camera visualizer](video-imgui.md)). Flips and rotation are in its toolbar. |
| `IplImageSaturationVisualizer` | `AllenNeuralDynamics.Core.Design;assembly=AllenNeuralDynamics.Core.Design` | Removed. Use `CameraVisualizer` (see [Video - ImGui camera visualizer](video-imgui.md)). Saturation is in its toolbar. |
| `IplImageSaturationVisualizerBuilder` | `AllenNeuralDynamics.VrForaging;assembly=AllenNeuralDynamics.Core.Design` | Removed. Use `CameraVisualizer` (see [Video - ImGui camera visualizer](video-imgui.md)). |

For each workflow file and each prefix that points to an old namespace above:

- **If the prefix is only used by moved types** (and their properties): change the `xmlns` declaration
  to the new namespace. Nothing else changes.
- **If the prefix is also used by types that did not move** (e.g. `p1:FfmpegVideoWriter` and
  `p1:StripDirectoryPath` both use `p1`): add a new declaration with an unused prefix, for example
  `xmlns:vid="clr-namespace:AllenNeuralDynamics.Video;assembly=AllenNeuralDynamics.Video"`, and change
  the prefix of the moved element **and of its property elements** to `vid`. Leave the other types on `p1`.

To find the uses of a prefix: search for `"p1:` (in `xsi:type` and `TypeArguments` attributes) and
`<p1:` / `</p1:` (property elements).

## C# replacements (`.cs`)

| Old | New |
|---|---|
| `using AllenNeuralDynamics.Core;` for `AindSpinnakerCapture`, `FfmpegVideoWriter` | `using AllenNeuralDynamics.Video;` |
| `using AllenNeuralDynamics.Core.Design;` for `AddImageWeighted`, `IplImageRotateVisualizer`, `IplImageSaturationVisualizer` | Removed; use `CameraVisualizer` (`using AllenNeuralDynamics.Video.Design;`). |
| `using AllenNeuralDynamics.VrForaging;` for `IplImageSaturationVisualizerBuilder` | Removed; use `CameraVisualizer`. |

Package references in `.csproj` files:

| If the project uses | Add |
|---|---|
| `AindSpinnakerCapture`, `FfmpegVideoWriter`, Spinnaker logging workflows | `AllenNeuralDynamics.Video` |
| Camera visualizers | `AllenNeuralDynamics.Video.Design` |
| Rendering workflows or shaders | `AllenNeuralDynamics.Rendering` |
| `AindManipulatorGui` | Removed; replaced by `AindManipulatorVisualizer` in `AllenNeuralDynamics.AindManipulator.Design` |

## Removed

| Removed | Replacement |
|---|---|
| `AllenNeuralDynamics.Core.Design.ImGuiControl` | None (unused). ImGui visualizers use `Bonsai.ImGui`. |
| `Hexa.NET.Utilities.Text.StrBuilder`, `Hexa.NET.Utilities.Text.Utf8Formatter`, `RuntimeTypeHandleHelper` (in Core.Design) | None (unused). |

## Dependency changes

These packages are no longer brought in by `AllenNeuralDynamics.Core` or `AllenNeuralDynamics.Core.Design`.
If a workflow uses them directly, add them to the Bonsai environment:

| Package | Now comes from |
|---|---|
| `Bonsai.Spinnaker` | `AllenNeuralDynamics.Video` |
| `Bonsai.Vision` | `AllenNeuralDynamics.Video`, `AllenNeuralDynamics.Rendering` |
| `Bonsai.Vision.Design` | Nothing (add directly if used) |
| `BonVision` (and `Bonsai.Shaders`) | `AllenNeuralDynamics.Rendering` |
| `Hexa.NET.ImGui`, `Hexa.NET.ImGui.Backends`, `Hexa.NET.ImPlot`, `OpenTK.GLControl` | Nothing (add directly if used) |
| `MathNet.Numerics` | Nothing (add directly if used) |
| `Bonsai.Gui` | Nothing (add directly if used) |

`AllenNeuralDynamics.Core` now references `Bonsai.System` directly (it used to come through `Bonsai.Vision`).

> [!WARNING]
> When the old `AllenNeuralDynamics.Core` is replaced, Bonsai's package restore also uninstalls the packages that
> only came in through it, and removes them from `Bonsai.config`. In the VR Foraging environment this removed
> `Bonsai.Vision`, `Bonsai.Vision.Design`, `Bonsai.Shaders` (and `.Design`, `.Rendering`), `Bonsai.Spinnaker`,
> `BonVision`, `Bonsai.Numerics`, `Bonsai.VR`, `Bonsai.System.Design` and `AssimpNet`. After upgrading, compare
> `Bonsai.config` with the previous version and add back every package your workflows use directly.

## Minimum Bonsai version

The packages now need **Bonsai 2.9 or newer**:

| Package | Old minimum | New minimum |
|---|---|---|
| `Bonsai.Core` | 2.8.x | 2.9.0 |
| `Bonsai.Scripting.Expressions` | 2.8.0 | 2.10.0 |
| `Harp.StepperDriver` (AindManipulator, HarpUtils) | 0.3.0 | 0.4.0 (what `CreateAindManipulator.bonsai` already needed; it failed to build with 0.3.0) |

`AllenNeuralDynamics.Core` and `AllenNeuralDynamics.AindManipulator` now also ship `net8.0` builds.
`AllenNeuralDynamics.AindManipulator` no longer depends on the `Bonsai` metapackage; it references `Bonsai.Core` and `Bonsai.Harp` instead,
and targets `net472` (was `net480`).

## ImGui foundation (Core.Design)

| Before | After |
|---|---|
| WinForms type visualizer `AllenNeuralDynamics.Core.Design.SoftwareEventVisualizer` (double-click a `SoftwareEvent` node) | Combinator `SoftwareEventVisualizer` (same namespace): place it under an `ImGuiVisualizer`/`ImPlotVisualizer`/`ImGuiPanel`, with the frame tick as Source1 and the events as Source2. Adds search, per-name toggles, pause and an event inspector. Saved layouts that pinned the old visualizer fall back to the default one. See [Core - ImGui visualizers](core-imgui.md). |
| `imviz:ImGuiVisualizerBuilder` / `imviz:ImPlotVisualizerBuilder` (Bonsai.ImGui) in AIND panels | `ImGuiPanel` from `clr-namespace:AllenNeuralDynamics.Core.Design;assembly=AllenNeuralDynamics.Core.Design` (adds `VSync`, `Theme`; ImPlot always on). Optional; the Bonsai.ImGui builders still work. |
| Local copies of `Latest<T>`, style, DPI and widget helpers (for example `HsfpStyle`, `HsfpDpi`, `HsfpUi`) | `Latest<T>`, `AindImGuiStyle`, `ImGuiDpi`, `ImGuiWidgets` in Core.Design. |
| `ImGui.GetIO().Handle->ConfigErrorRecoveryEnableAssert = 0;` in each visualizer | Not needed: Bonsai.ImGui 0.2.0 turns assertions off, and `AindImGuiStyle` does it too. |

`AllenNeuralDynamics.Core.Design` now depends on `Bonsai.ImGui.Design` 0.2.0 and `Bonsai.ImPlot` 0.2.0
(and through them `Bonsai.Design` 2.9.0).
