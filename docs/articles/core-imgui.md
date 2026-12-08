Core - ImGui visualizers
========================

`AllenNeuralDynamics.Core.Design` contains the shared layer for visualizers drawn with
[Dear ImGui](https://github.com/ocornut/imgui) through [Bonsai.ImGui](https://github.com/bonsai-rx/imgui).
Device and task packages build their visualizers on it, so they share one look and one set of rules.

## Panels: `ImGuiPanel`

`ImGuiPanel` replaces `ImGuiVisualizer` and `ImPlotVisualizer` from Bonsai.ImGui. It emits a
notification on every frame; operators downstream draw on that notification, as with the
Bonsai.ImGui builders. It adds:

| Property | Default | What it does |
|---|---|---|
| `FrameRate` | 50 | Frames drawn per second. Lower it to leave more CPU and GPU time to the rest of the workflow (for example, the VR render loop). |
| `VSync` | false | Whether buffer swaps wait for the monitor refresh. It is set explicitly, because drivers differ in their default; when on, every frame can block the UI thread until the next refresh. |
| `Theme` | Dark | `Dark` or `Light`. Applied before anything downstream draws. |

ImPlot is always available inside a panel. Frame rate and vertical sync apply to the top-level
panel of a visualizer window; panels nested inside it draw at its rate.

## Type visualizers: `ImGuiDialogVisualizer`

For a visualizer of one type (double-click on a node), derive from `ImGuiDialogVisualizer` and implement:

- `Receive(object value)`: called on the thread that produced the value, as it arrives.
- `Draw()`: called on the UI thread, once per frame, inside a window filling the visualizer.

Hand values from one to the other safely: keep the latest with `Latest<T>`, or a buffer behind a
lock. `FrameRate`, `VSync`, `Theme` and `DefaultSize` can be overridden. Recoverable ImGui errors
(for example, an unbalanced `Push`/`Pop`) are counted and shown at the bottom of the window instead
of stopping the visualizer.

## Style, DPI and widgets

- `AindImGuiStyle.Apply(theme)`: sizes, font (Segoe UI) and colors. Panels and dialog visualizers
  call it for you; call it yourself only when drawing in a host of your own.
- `ImGuiDpi.Px(value)`: converts a size written for 96 DPI to the current monitor. Write every
  fixed size through it. `ImGuiDpi.FitWidth(text, min)` sizes buttons and columns to their text.
- `ImGuiWidgets`: shared colors (`Muted`, `Good`, `Bad`, `Warning`, `Primary`, `Danger`) and
  widgets: `SectionHeader`, `ColoredButton`, `Pill`, `Tile`, `Tooltip`, `HelpMarker` and
  `ConfirmButton` (asks in a modal popup before acting).

## Software events

Double-click any `SoftwareEvent` stream to open `SoftwareEventVisualizer`:

- Search by name (comma-separated terms, any match), optionally in the event data too.
- Show or hide names from the **Names** list, with a count per name.
- **Live/Paused** freezes the table; events are still recorded.
- Click a row to see the event: timestamps, frame, data type, and the data as indented JSON
  (**Copy** puts it on the clipboard).
- Choose how many events are kept (100 to 20000).

To place the same view inside a panel, use `SoftwareEventLogPanel`, with the panel frames as the
first input and the software events as the second.

## Testing

`tests/AllenNeuralDynamics.Core.Design.Tests` runs ImGui frames without a window or a GPU
(`HeadlessImGui`), so drawing code is tested in CI. A test fails if the frame raised a
recoverable ImGui error. Use it for every new visualizer: draw empty, full and selected states,
and check `Errors` is empty.
