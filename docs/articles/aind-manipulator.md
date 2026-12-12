AIND Manipulator
=================

# Assembly instructions

The manipulator is composed of two main components:

- The physical manipulator composed of multiple axis that makes up a configuration (e.g. a 4 axis manipulator)
- A controller board that interfaces with the manipulator and the computer

## Physical manipulator

The physical manipulator is expected to be assembled as per the following figure. The color of the axis is indicative of the color of the cable that should be connected to the corresponding port on the controller board.

![Manipulator](~/images/aind_manipulator_3d.png)

| Motor | Axis                                                  | Cable Color        |
|-------|-------------------------------------------------------|--------------|
| 0     | X (lateral)                                           | Blue         |
| 1     | Y1 (forward, "port", motor's left mouse's right)      | Red          |
| 2     | Y2 (forward, "starboard", motor's right mouse's left) | Green        |
| 3     | Z (vertical)                                          | White/Silver |


Each motor should also be wired to its respective cable following the color code below:

- Green (B+)
- Green-White (B-)
- Red (A+)
- Red-White (A-)

Finally, each end-of-travel switch follows the color code below:

- Blue (GND)
- White (Signal)
- Brown (+V)


## Controller board

### Bonsai Interface

To interface with the motors, the user can choose to use the Harp package for the [Harp.StepperDriver](https://github.com/harp-tech/device.stepperdriver). For simplicity, we maintain our own wrapper with core functionality and user-interface. The user can install it from the [Aind Nuget feed](https://www.nuget.org/packages/AllenNeuralDynamics.AindManipulator/). The user interface is in the separate `AllenNeuralDynamics.AindManipulator.Design` package.

The interface with the manipulator is handled by two operators:

- `CreateAindManipulator`, which sets the initial settings of the manipulator and implements the `StopMotors`, `HomeMotors`, `MoveTo` and `MoveBy` operations.
- `AindManipulatorVisualizer` (in `AllenNeuralDynamics.AindManipulator.Design`), an ImGui front-end for the user to interact with the manipulator (see below).

#### Load a configuration
`CreateAindManipulator` expects settings to be passed via a `AindManipulatorCalibration` class. This class can defined using the respective schema in [`Aind.Behavior.Services` repository](https://github.com/AllenNeuralDynamics/Aind.Behavior.Services). An example on how to generate a configuration file [can be found here](https://github.com/AllenNeuralDynamics/Aind.Behavior.Services/blob/main/examples/aind_manipulator.py). The Json file can be passed to the operator using the following pattern:

:::workflow
![AindManipulatorFromJson](~/workflows/AindManipulatorFromJson.bonsai)
:::

Alternatively, an operator is provided for quickly defining the settings in the workflow directly. This can be done using the following pattern:

:::workflow
![AindManipulatorFromDefault](~/workflows/AindManipulatorFromDefault.bonsai)
:::

#### Front-end interface (ImGui)

The user interface talks to the manipulator through one object, a `ManipulatorChannel`, kept in one
`BehaviorSubject`. To rename a manipulator, or run several, change that one subject name.

1. `CreateManipulatorChannel` creates the channel (its `Name` is the manipulator name); store it in a `BehaviorSubject`.
2. `ConnectManipulatorChannel` (an included workflow) connects the channel to the subjects of
   `CreateAindManipulator`: it publishes the position, moving, homed and homing state, and forwards
   the commands to `MoveTo`, `MoveBy`, `StopMotors`, `HomeMotors` and `GoToInitialPosition`.
3. `AindManipulatorVisualizer` (in `AllenNeuralDynamics.AindManipulator.Design`) draws the controls
   under an `ImGuiPanel` (or any Bonsai.ImGui visualizer builder): the frame tick is its first input
   and the channel its second. Its `Name` is shown in the title bar.
   `Layout` is `Auto` (side by side when there is room), `Horizontal` (position card with the action
   buttons in a 2x2 grid under it, jog controls beside) or `Vertical` (stacked); `ShowTitle` hides the header.
   `JogPanel = Floating` hides the jog controls behind a **Jog** button in the header that opens them in a floating window (closing it stops any jog), so the panel stays compact.

:::workflow
![AindManipulatorImGui](~/workflows/AindManipulatorImGui.bonsai)
:::

The controls:

- **Locked until homed.** **Home** unlocks them. Clicking **Locked** before homing asks for
  confirmation (the positions may be wrong and the limits unknown). Clicking **Unlocked** locks them again.
- **STOP** always works, even while locked or homing.
- **Joystick** for X (horizontal) and Z (vertical), **throttles** for Y1 and Y2, yoked by default
  (they move together, keeping their offset). All spring back to the center on release, which stops the motion.
  How far a control is pushed sets the speed, up to the selected max speed (0.1, 0.5 or 2 mm/s).
- **Step buttons** (- / +) next to each axis position move that axis by the selected step (0.01, 0.1 or 1 mm) per click.
- **Go to init**, and **Move to…** (pre-filled with the current position; warns when a target is outside the axis limits).
- **Disabled axes:** axes the calibration does not list in `AxisConfiguration` are shown greyed out as *Disabled* and never move.
- **Limits** (`MinLimit`/`MaxLimit`, in mm) are enforced by the UI: jogging and the step buttons stop at a limit (an axis already outside its limits can only move back towards them), **Move to…** refuses targets outside the limits, and **Go to init** is disabled when the initial position is outside them. A bar under each position shows where the axis is between its limits; invalid limits (max not greater than min) are flagged with a dashed warning line.

Jogging streams absolute moves (`MoveTo`) about every 50 ms. Each target is at most `Lead`
seconds of travel (0.3 s by default) ahead of the measured position and is clamped to the axis
limits, so if the UI freezes the motor coasts at most that far. Releasing a control, locking, or
closing the visualizer sends `StopMotors`.

#### Controlling the manipulator

The easiest way to control the manipulator without using the user-interface is to directly interact with the  `StopMotors`, `HomeMotors`, `MoveTo` and `MoveBy` subjects.

If the user wants to control the manipulator using the Harp interface, `StepperMotorCommands` and `StepperMotorEvents` can be used to send and receive commands and events respectively.