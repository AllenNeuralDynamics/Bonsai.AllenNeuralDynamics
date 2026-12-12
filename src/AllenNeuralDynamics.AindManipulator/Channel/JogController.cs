using System;

namespace AllenNeuralDynamics.AindManipulator
{
    /// <summary>
    /// Turns joystick-like speeds into a stream of absolute moves, for manipulators without a
    /// native velocity mode.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While any axis has a non-zero speed, <see cref="Update"/> moves a target position by
    /// speed × <see cref="MaxSpeed"/> × elapsed time and returns a MoveTo command every
    /// <see cref="UpdateInterval"/>. The hardware handles back-to-back absolute moves smoothly.
    /// </para>
    /// <para>
    /// The target never leads the measured position by more than <see cref="Lead"/> seconds of
    /// travel, so if updates stop (for example, the UI freezes) the motor coasts at most that far.
    /// Only the axes of the calibration move. Targets never go past the axis limits; an axis
    /// already outside its limits can only move back towards them. Releasing (all speeds zero)
    /// returns one Stop command.
    /// </para>
    /// </remarks>
    public sealed class JogController
    {
        ManipulatorPosition target;
        double sinceSend;
        double maxSpeed = 0.5;
        double lead = 0.3;
        double updateInterval = 0.05;

        /// <summary>Gets or sets the speed at full deflection, in mm/s.</summary>
        public double MaxSpeed
        {
            get => maxSpeed;
            set => maxSpeed = Math.Max(0, value);
        }

        /// <summary>Gets or sets how far ahead of the measured position the target may be, in seconds of travel.</summary>
        public double Lead
        {
            get => lead;
            set => lead = Math.Max(0, value);
        }

        /// <summary>Gets or sets the interval between MoveTo commands, in seconds.</summary>
        public double UpdateInterval
        {
            get => updateInterval;
            set => updateInterval = Math.Max(0.001, value);
        }

        /// <summary>Gets whether a jog is in progress.</summary>
        public bool IsJogging => !(target is null);

        /// <summary>Gets the current target, in mm, or null when not jogging.</summary>
        public ManipulatorPosition Target => target is null ? null : ManipulatorCommand.Copy(target);

        /// <summary>
        /// Advances the jog by <paramref name="elapsed"/> seconds.
        /// </summary>
        /// <param name="state">The latest manipulator state.</param>
        /// <param name="speeds">The speed of each axis, from -1 to 1 (fraction of <see cref="MaxSpeed"/>).</param>
        /// <param name="elapsed">The time since the last update, in seconds.</param>
        /// <returns>The command to send, or null.</returns>
        public ManipulatorCommand Update(ManipulatorState state, ManipulatorPosition speeds, double elapsed)
        {
            if (state == null || speeds is null || !HasSpeed(state, speeds)) return Release();

            elapsed = Math.Max(0, elapsed);
            var first = target is null;
            if (first)
            {
                target = ManipulatorCommand.Copy(state.Position);
            }

            var maxLead = MaxSpeed * Lead;
            foreach (var axis in state.Axes)
            {
                var speed = Math.Max(-1, Math.Min(1, speeds[axis]));
                if (speed == 0) continue;
                var position = state.Position[axis];
                var next = target[axis] + speed * MaxSpeed * elapsed;
                next = Math.Max(position - maxLead, Math.Min(position + maxLead, next));
                target[axis] = state.ClampToLimits(axis, position, next);
            }

            sinceSend += elapsed;
            if (!first && sinceSend < UpdateInterval) return null;
            sinceSend = 0;
            return ManipulatorCommand.MoveTo(target);
        }

        /// <summary>Ends the jog. Returns a Stop command if a jog was in progress, otherwise null.</summary>
        public ManipulatorCommand Release()
        {
            if (target is null) return null;
            target = null;
            sinceSend = 0;
            return ManipulatorCommand.Stop();
        }

        // Only enabled axes count: a speed on a disabled axis is ignored.
        static bool HasSpeed(ManipulatorState state, ManipulatorPosition speeds)
        {
            foreach (var axis in state.Axes)
            {
                if (speeds[axis] != 0) return true;
            }
            return false;
        }
    }
}
