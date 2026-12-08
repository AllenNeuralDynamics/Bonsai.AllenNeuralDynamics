using System;
using System.Collections.Generic;

namespace AllenNeuralDynamics.AindManipulator.Design
{
    /// <summary>
    /// Specifies how the joystick and throttles move the manipulator.
    /// </summary>
    public enum ManipulatorJogMode
    {
        /// <summary>How far the control is pushed sets the speed.</summary>
        Velocity,

        /// <summary>Each push to the edge moves one step.</summary>
        Step
    }

    /// <summary>
    /// The control logic of the manipulator visualizer, without drawing: locking, the unlock
    /// override, and turning control deflections into commands.
    /// </summary>
    internal sealed class ManipulatorControl
    {
        internal const float DeadZone = 0.05f;
        internal const float StepEdge = 0.9f;
        static readonly Axis[] Axes = { Axis.X, Axis.Y1, Axis.Y2, Axis.Z };

        readonly JogController jog = new JogController();
        readonly HashSet<Axis> stepArmed = new HashSet<Axis>();
        bool userLocked;
        bool overrideUnlock;

        /// <summary>Gets the jog controller (max speed, lead, update interval).</summary>
        public JogController Jog => jog;

        /// <summary>Gets or sets how the controls move the manipulator.</summary>
        public ManipulatorJogMode Mode { get; set; } = ManipulatorJogMode.Velocity;

        /// <summary>Gets or sets the step size in step mode, in mm.</summary>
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
        /// Turns the control deflections of one frame into commands.
        /// </summary>
        /// <param name="state">The latest state.</param>
        /// <param name="deflection">The deflection of each axis control, from -1 to 1.</param>
        /// <param name="elapsed">Seconds since the last frame.</param>
        /// <param name="commands">Receives the commands to send.</param>
        public void Update(ManipulatorState state, ManipulatorPosition deflection, double elapsed, List<ManipulatorCommand> commands)
        {
            var active = state != null && !IsLocked(state) && !state.IsHoming;
            if (!active) deflection = new ManipulatorPosition();
            foreach (var axis in Axes)
            {
                if (Math.Abs(deflection[axis]) < DeadZone) deflection[axis] = 0;
            }

            if (Mode == ManipulatorJogMode.Velocity)
            {
                stepArmed.Clear();
                Add(commands, jog.Update(state, deflection, elapsed));
                return;
            }

            Add(commands, jog.Release());
            var offset = new ManipulatorPosition();
            var any = false;
            foreach (var axis in Axes)
            {
                var value = deflection[axis];
                if (Math.Abs(value) >= StepEdge)
                {
                    // One step per push: the control must come back before the next one.
                    if (stepArmed.Add(axis))
                    {
                        offset[axis] = Math.Sign(value) * StepSize;
                        any = true;
                    }
                }
                else if (Math.Abs(value) < StepEdge / 2)
                {
                    stepArmed.Remove(axis);
                }
            }
            if (any) commands.Add(ManipulatorCommand.MoveBy(offset));
        }

        /// <summary>Stops any jog in progress. Returns the Stop command, or null.</summary>
        public ManipulatorCommand Release() => jog.Release();

        static void Add(List<ManipulatorCommand> commands, ManipulatorCommand command)
        {
            if (command != null) commands.Add(command);
        }
    }
}
