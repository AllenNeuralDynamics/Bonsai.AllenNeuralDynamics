using System;
using System.Collections.Generic;

namespace AllenNeuralDynamics.AindManipulator.Design
{
    /// <summary>
    /// The control logic of the manipulator visualizer, without drawing: locking, the unlock
    /// override, jogging with the joystick and throttles, and the per-axis step buttons.
    /// </summary>
    internal sealed class ManipulatorControl
    {
        internal const float DeadZone = 0.05f;
        static readonly Axis[] Axes = { Axis.X, Axis.Y1, Axis.Y2, Axis.Z };

        readonly JogController jog = new JogController();
        bool userLocked;
        bool overrideUnlock;

        /// <summary>Gets the jog controller (max speed, lead, update interval).</summary>
        public JogController Jog => jog;

        /// <summary>Gets or sets the distance of one step button press, in mm.</summary>
        public double StepSize { get; set; } = 0.1;

        /// <summary>
        /// Gets whether motion controls are locked: until the axes are homed (unless unlocked
        /// manually), or when locked by the user. Stop always works.
        /// </summary>
        public bool IsLocked(ManipulatorState state)
        {
            if (userLocked) return true;
            var homed = state != null && state.IsHomed;
            return !homed && !overrideUnlock;
        }

        /// <summary>Gets whether motion controls can be used now (unlocked and not homing).</summary>
        public bool CanMove(ManipulatorState state) => state != null && !IsLocked(state) && !state.IsHoming;

        /// <summary>Gets whether unlocking needs confirmation (the axes are not homed).</summary>
        public bool UnlockNeedsConfirmation(ManipulatorState state)
        {
            return !userLocked && (state == null || !state.IsHomed) && !overrideUnlock;
        }

        /// <summary>Locks the motion controls.</summary>
        public void Lock() => userLocked = true;

        /// <summary>
        /// Unlocks the motion controls. When the axes are not homed, <paramref name="confirmed"/>
        /// must be true (the user accepted the override).
        /// </summary>
        public bool Unlock(ManipulatorState state, bool confirmed)
        {
            if (UnlockNeedsConfirmation(state))
            {
                if (!confirmed) return false;
                overrideUnlock = true;
            }
            userLocked = false;
            return true;
        }

        /// <summary>
        /// Turns the joystick and throttle deflections of one frame into jog commands.
        /// </summary>
        /// <param name="state">The latest state.</param>
        /// <param name="deflection">The deflection of each axis control, from -1 to 1.</param>
        /// <param name="elapsed">Seconds since the last frame.</param>
        /// <param name="commands">Receives the commands to send.</param>
        public void Update(ManipulatorState state, ManipulatorPosition deflection, double elapsed, List<ManipulatorCommand> commands)
        {
            if (!CanMove(state)) deflection = new ManipulatorPosition();
            foreach (var axis in Axes)
            {
                if (Math.Abs(deflection[axis]) < DeadZone) deflection[axis] = 0;
            }
            var command = jog.Update(state, deflection, elapsed);
            if (command != null) commands.Add(command);
        }

        /// <summary>
        /// Returns the command that moves <paramref name="axis"/> by one step in
        /// <paramref name="direction"/> (+1 or -1), or null when motion is not allowed. A step
        /// that would cross a limit stops at the limit; at (or past) the limit it is null.
        /// Disabled axes never step.
        /// </summary>
        public ManipulatorCommand Step(ManipulatorState state, Axis axis, int direction)
        {
            if (!CanStep(state, axis, direction)) return null;
            var position = state.Position[axis];
            var target = state.ClampToLimits(axis, position, position + Math.Sign(direction) * StepSize);
            var offset = new ManipulatorPosition();
            offset[axis] = target - position;
            return ManipulatorCommand.MoveBy(offset);
        }

        /// <summary>
        /// Gets whether a step of <paramref name="axis"/> in <paramref name="direction"/> would
        /// move it: motion is allowed, the axis is enabled and not at the limit in that direction.
        /// </summary>
        public bool CanStep(ManipulatorState state, Axis axis, int direction)
        {
            if (!CanMove(state) || direction == 0 || !state.IsEnabled(axis)) return false;
            var position = state.Position[axis];
            var target = state.ClampToLimits(axis, position, position + Math.Sign(direction) * StepSize);
            return Math.Abs(target - position) > 1e-9;
        }

        /// <summary>Stops any jog in progress. Returns the Stop command, or null.</summary>
        public ManipulatorCommand Release() => jog.Release();
    }
}
