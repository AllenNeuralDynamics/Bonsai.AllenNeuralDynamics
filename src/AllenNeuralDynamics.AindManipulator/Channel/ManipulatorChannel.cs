using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace AllenNeuralDynamics.AindManipulator
{
    /// <summary>
    /// Specifies what a <see cref="ManipulatorCommand"/> asks the manipulator to do.
    /// </summary>
    public enum ManipulatorCommandKind
    {
        /// <summary>Stop all motors.</summary>
        Stop,

        /// <summary>Home all axes.</summary>
        Home,

        /// <summary>Move to the initial position of the calibration.</summary>
        GoToInitialPosition,

        /// <summary>Move every axis to <see cref="ManipulatorCommand.Position"/> (mm).</summary>
        MoveTo,

        /// <summary>Move every axis by <see cref="ManipulatorCommand.Position"/> (mm).</summary>
        MoveBy
    }

    /// <summary>
    /// A command sent to a manipulator through a <see cref="ManipulatorChannel"/>.
    /// </summary>
    public sealed class ManipulatorCommand
    {
        ManipulatorCommand(ManipulatorCommandKind kind, ManipulatorPosition position)
        {
            Kind = kind;
            Position = position;
        }

        /// <summary>Gets what the command asks for.</summary>
        public ManipulatorCommandKind Kind { get; }

        /// <summary>Gets the target (MoveTo) or offset (MoveBy), in mm; null for other kinds.</summary>
        public ManipulatorPosition Position { get; }

        /// <summary>Creates a command that stops all motors.</summary>
        public static ManipulatorCommand Stop() => new ManipulatorCommand(ManipulatorCommandKind.Stop, null);

        /// <summary>Creates a command that homes all axes.</summary>
        public static ManipulatorCommand Home() => new ManipulatorCommand(ManipulatorCommandKind.Home, null);

        /// <summary>Creates a command that moves to the initial position.</summary>
        public static ManipulatorCommand GoToInitialPosition() => new ManipulatorCommand(ManipulatorCommandKind.GoToInitialPosition, null);

        /// <summary>Creates a command that moves every axis to <paramref name="position"/> (mm).</summary>
        public static ManipulatorCommand MoveTo(ManipulatorPosition position) =>
            new ManipulatorCommand(ManipulatorCommandKind.MoveTo, Copy(position ?? throw new ArgumentNullException(nameof(position))));

        /// <summary>Creates a command that moves every axis by <paramref name="offset"/> (mm).</summary>
        public static ManipulatorCommand MoveBy(ManipulatorPosition offset) =>
            new ManipulatorCommand(ManipulatorCommandKind.MoveBy, Copy(offset ?? throw new ArgumentNullException(nameof(offset))));

        internal static ManipulatorPosition Copy(ManipulatorPosition value)
        {
            return new ManipulatorPosition { X = value.X, Y1 = value.Y1, Y2 = value.Y2, Z = value.Z };
        }

        /// <inheritdoc/>
        public override string ToString() => Position is null ? Kind.ToString() : $"{Kind} {Position}";
    }

    /// <summary>
    /// The state of a manipulator, published through a <see cref="ManipulatorChannel"/>.
    /// </summary>
    public sealed class ManipulatorState
    {
        static readonly Axis[] AllAxes = { Axis.X, Axis.Y1, Axis.Y2, Axis.Z };

        /// <summary>Initializes a new state.</summary>
        public ManipulatorState(ManipulatorPosition position, bool isMoving, bool isHomed, bool isHoming, AindManipulatorCalibration calibration)
        {
            Position = ManipulatorCommand.Copy(position ?? new ManipulatorPosition());
            IsMoving = isMoving;
            IsHomed = isHomed;
            IsHoming = isHoming;
            Calibration = calibration;
            Axes = calibration?.AxisConfiguration != null
                ? AllAxes.Where(axis => calibration.AxisConfiguration.Any(config => config.Axis == axis)).ToArray()
                : AllAxes;
        }

        /// <summary>Gets the position of each axis, in mm.</summary>
        public ManipulatorPosition Position { get; }

        /// <summary>Gets whether any motor is moving.</summary>
        public bool IsMoving { get; }

        /// <summary>Gets whether the axes were homed.</summary>
        public bool IsHomed { get; }

        /// <summary>Gets whether homing is in progress.</summary>
        public bool IsHoming { get; }

        /// <summary>Gets the calibration (axes, limits, initial position), or null.</summary>
        public AindManipulatorCalibration Calibration { get; }

        /// <summary>Gets the axes the device has, in X, Y1, Y2, Z order.</summary>
        public IReadOnlyList<Axis> Axes { get; }

        /// <summary>
        /// Returns the travel limits of <paramref name="axis"/> in mm, or false when the
        /// calibration has none (or they are not a valid range).
        /// </summary>
        public bool TryGetLimits(Axis axis, out double min, out double max)
        {
            var config = Calibration?.AxisConfiguration?.FirstOrDefault(c => c.Axis == axis);
            min = config?.MinLimit ?? 0;
            max = config?.MaxLimit ?? 0;
            return config != null && max > min;
        }

        /// <summary>Gets whether <paramref name="axis"/> is configured in the calibration (enabled).</summary>
        public bool IsEnabled(Axis axis) => Axes.Contains(axis);

        /// <summary>
        /// Gets whether the calibration configures <paramref name="axis"/> with limits that are
        /// not a valid range (max not greater than min). Such an axis moves without limits.
        /// </summary>
        public bool HasInvalidLimits(Axis axis)
        {
            var config = Calibration?.AxisConfiguration?.FirstOrDefault(c => c.Axis == axis);
            return config != null && !(config.MaxLimit > config.MinLimit);
        }

        /// <summary>Gets whether <paramref name="value"/> is within the limits of <paramref name="axis"/> (true when it has none).</summary>
        public bool IsWithinLimits(Axis axis, double value)
        {
            return !TryGetLimits(axis, out var min, out var max) || (value >= min && value <= max);
        }

        /// <summary>
        /// Clamps a target for <paramref name="axis"/> so that motion from <paramref name="position"/>
        /// never goes further past a limit. An axis already outside its limits may move back
        /// towards them but is never pulled there.
        /// </summary>
        public double ClampToLimits(Axis axis, double position, double target)
        {
            if (!TryGetLimits(axis, out var min, out var max)) return target;
            var lower = Math.Min(min, position);
            var upper = Math.Max(max, position);
            return Math.Max(lower, Math.Min(upper, target));
        }
    }

    /// <summary>
    /// Connects a manipulator to its user interfaces through one object: the device side
    /// publishes <see cref="ManipulatorState"/> and receives <see cref="ManipulatorCommand"/>s;
    /// user interfaces do the opposite.
    /// </summary>
    /// <remarks>
    /// Keep the channel in one BehaviorSubject. Renaming the manipulator, or running several,
    /// then means changing one subject name.
    /// </remarks>
    public sealed class ManipulatorChannel
    {
        readonly BehaviorSubject<ManipulatorState> state = new BehaviorSubject<ManipulatorState>(null);
        readonly Subject<ManipulatorCommand> commands = new Subject<ManipulatorCommand>();

        /// <summary>Initializes a new channel.</summary>
        public ManipulatorChannel(string name)
        {
            Name = name ?? string.Empty;
        }

        /// <summary>Gets the name of the manipulator.</summary>
        public string Name { get; }

        /// <summary>Gets the latest state, or null before the first one.</summary>
        public ManipulatorState LatestState => state.Value;

        /// <summary>Gets the states published by the device side (replays the latest).</summary>
        public IObservable<ManipulatorState> State => state.Where(value => value != null);

        /// <summary>Gets the commands sent by user interfaces.</summary>
        public IObservable<ManipulatorCommand> Commands => commands;

        /// <summary>Publishes a new state (device side).</summary>
        public void Publish(ManipulatorState value) => state.OnNext(value);

        /// <summary>Sends a command (user interface side).</summary>
        public void Send(ManipulatorCommand command) => commands.OnNext(command ?? throw new ArgumentNullException(nameof(command)));

        /// <inheritdoc/>
        public override string ToString() => string.IsNullOrEmpty(Name) ? nameof(ManipulatorChannel) : Name;
    }
}
