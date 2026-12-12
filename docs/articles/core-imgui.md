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
| `VSync` | false | Whether buffer swaps wait for the monitor refresh. It is set explicitly, because drivers differ in their default; when on, every frame can block the UI thread until the next refresh. |
| `Theme` | Dark | `Dark` or `Light`. Applied before anything downstream draws. |

ImPlot is always available inside a panel. The frame rate is set by the Bonsai.ImGui host. Vertical sync applies to the top-level
panel of a visualizer window.

## Layout: tables, tabs and regions

Lay out a panel with ImGui, not WinForms panels: one `ImGuiPanel` per window, and the
Bonsai.ImGui layout builders downstream of it.

- Columns: `TableBuilder` (for example `Flags = Resizable BordersInnerV SizingStretchSame`), then one
  `TableNextColumnBuilder` per cell.
- Tabs: `TabBarBuilder`, then one `TabItemBuilder` per tab (the label is `Text`).
- Rows: `ImGuiRegion` (`ImGuiRegionBuilder`). A table cell is not a window, so a plot in a cell
  fills down to the bottom of the window; put each row in a region instead. `Top` and `Height` are
  fractions of the window (`Height` 0 fills the rest below `Top`), `MinHeight` is in 96-DPI pixels,
  `Card` draws a rounded background, and `Title` an optional header.
  `Left` and `Width` (fractions; `Left` -1 = current position, `Width` 0 = rest of the row) place
  regions side by side, whatever order they are drawn in. `Scale` shrinks or grows the content
  (sizes and font) and restores the style afterwards. Content that does not fit scrolls.
  `ImGuiDpi.PushScale(factor)`/`PopScale()` do the same for a block of your own.

Branches of a workflow are not guaranteed to draw in the order of their edges, so give every row
a `Top`: rows without one follow whatever was drawn before them and can swap.

Inside a nested workflow (for example `Defer`), send the panel through a `PublishSubject` to the
output and draw from a `SubscribeSubject` of it. Drawing from a branch of the panel itself
inside a nested workflow leaves the panel empty. In a tab control, the tab title is the panel `Name`.

## Convention: every UI draws on the tick

Every ImGui UI in these packages is a combinator whose first input is the frame tick of a
Bonsai.ImGui visualizer builder (`ImGuiVisualizer`, `ImPlotVisualizer` or `ImGuiPanel`), as in
VR Foraging (`PatchStateVisualizer`):

```csharp
public IObservable<Unit> Process<TTickSource>(IObservable<TTickSource> frames, IObservable<TData> data)
```

- Data arrives on its own thread; keep it with `Latest<T>` (or a buffer behind a lock), and draw
  only on `frames`.
- UIs without data take the tick alone and pass it through: `IObservable<TSource> Process<TSource>(IObservable<TSource> source)`.
- UIs that send commands return them instead of `Unit`.
- Call `ImGuiDpi.Apply()` before drawing so sizes follow the monitor, whatever builder is used.
  Colors belong to the builder (`ImGuiPanel.Theme`), so a UI does not set them.

There are no self-hosted type visualizers: the window, frame rate and layout always come from the
workflow.

## Style, DPI and widgets

- `AindImGuiStyle.Apply(theme)`: sizes, font (Segoe UI) and colors. `ImGuiPanel` calls it for you; call it yourself only when drawing in a host of your own.
- `ImGuiDpi.Px(value)`: converts a size written for 96 DPI to the current monitor. Write every
  fixed size through it. `ImGuiDpi.FitWidth(text, min)` sizes buttons and columns to their text.
- `ImGuiWidgets`: shared colors (`Muted`, `Good`, `Bad`, `Warning`, `Primary`, `Danger`) and
  widgets: `SectionHeader`, `ColoredButton`, `PopOutButton` (the "open in a new window" icon), `Pill`, `Tile`, `Tooltip`, `HelpMarker` and
  `ConfirmButton` (asks in a modal popup before acting).

## Software events

`SoftwareEventVisualizer` takes the frame tick and a `SoftwareEvent` stream:

- Search by name (comma-separated terms, any match), optionally in the event data too.
- Show or hide names from the **Names** list, with a count per name.
- **Live/Paused** freezes the table; events are still recorded.
- Click a row to see the event: timestamps, frame, data type, and the data as indented JSON
  (**Copy** puts it on the clipboard).
- Choose how many events are kept (100 to 20000).


## Shared UIs

All take the frame tick as their first input.

| Operator | Inputs | Output | What it draws |
|---|---|---|---|
| `TableVisualizer` | tick | the tick | The public properties and fields of `Item` (map it with PropertyMapping) as a two-column table, or with `Inline` as chips that wrap. Same properties as the VR Foraging version. |
| `PropertyEditorVisualizer` | tick, objects | edited copies | Editors for the properties of the latest object (numbers, bool, enums, strings, nullables, nested objects). With `Mode = Apply` (default), edits are emitted on **Apply**; a new input does not overwrite unapplied edits (**Revert** loads it). With `Mode = Immediate`, every change is emitted. It edits a copy, so other operators only see whole objects. Honors `Browsable`, `ReadOnly`, `Description`, `Category`, `DisplayName` and `Range`. |
| `LauncherVisualizer` | tick | `LauncherCommand` | Start/Stop, the session details (`Subject`, `SessionName`, `Experimenter`, `RigName`, `DataPath`; hide them with `ShowSession`) and a note box with the sent notes beside it. `StartEnabled`, `StartText` (for example a countdown) and `Status` follow the task. If `StartWarning` or `StartConfirmation` is set, Start asks first; starting despite a warning emits a `HardwareQA` command. `ShowStop` shows Stop (`StopExperiment`) and End (`EndExperiment`) side by side. `StatusWidth` (> 0) shows the status in a fixed column beside the buttons. `ShowButtons` and `ShowNotes` draw the buttons and the notes in separate places (for example, two launchers on the same channel). Split the commands with `LauncherCommandOfKind`. |

## Testing

`tests/AllenNeuralDynamics.Core.Design.Tests` runs ImGui frames without a window or a GPU
(`HeadlessImGui`), so drawing code is tested in CI. A test fails if the frame raised a
recoverable ImGui error. Use it for every new visualizer: draw empty, full and selected states,
and check `Errors` is empty.
