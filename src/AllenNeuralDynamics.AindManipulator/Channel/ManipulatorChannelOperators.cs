using System;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;

namespace AllenNeuralDynamics.AindManipulator
{
    /// <summary>
    /// Represents an operator that creates the channel connecting a manipulator to its user interfaces.
    /// </summary>
    [Description("Creates the channel connecting a manipulator to its user interfaces. Store it in a BehaviorSubject.")]
    public class CreateManipulatorChannel : Source<ManipulatorChannel>
    {
        /// <summary>Gets or sets the name of the manipulator.</summary>
        [Description("The name of the manipulator.")]
        public string Name { get; set; } = "Manipulator";

        /// <summary>Creates one channel per subscription.</summary>
        public override IObservable<ManipulatorChannel> Generate()
        {
            return Observable.Defer(() => Observable.Return(new ManipulatorChannel(Name)));
        }
    }

    /// <summary>
    /// Represents an operator that publishes the manipulator state to a channel and returns the
    /// commands sent to it.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Publishes the manipulator state to the channel and returns the commands sent to it. Inputs: channel, position (mm), is moving, is homed, is homing, calibration. Inputs that have not emitted yet count as zero/false/none.")]
    public class ConnectManipulatorChannel
    {
        /// <summary>
        /// Publishes a new state whenever any input changes, and returns the commands of the latest channel.
        /// </summary>
        public IObservable<ManipulatorCommand> Process(
            IObservable<ManipulatorChannel> channel,
            IObservable<ManipulatorPosition> position,
            IObservable<bool> isMoving,
            IObservable<bool> isHomed,
            IObservable<bool> isHoming,
            IObservable<AindManipulatorCalibration> calibration)
        {
            return channel.Select(target =>
            {
                var states = Observable.CombineLatest(
                    position.StartWith(new ManipulatorPosition()),
                    isMoving.StartWith(false),
                    isHomed.StartWith(false),
                    isHoming.StartWith(false),
                    calibration.StartWith((AindManipulatorCalibration)null),
                    (p, moving, homed, homing, c) => new ManipulatorState(p, moving, homed, homing, c));
                return Observable.Using(
                    () => states.Subscribe(target.Publish),
                    _ => target.Commands);
            }).Switch();
        }
    }

    /// <summary>
    /// Represents an operator that keeps only the manipulator commands of one kind.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Keeps only the manipulator commands of the given kind.")]
    public class ManipulatorCommandOfKind
    {
        /// <summary>Gets or sets the kind of command to keep.</summary>
        [Description("The kind of command to keep.")]
        public ManipulatorCommandKind Kind { get; set; }

        /// <summary>Keeps the commands of <see cref="Kind"/>.</summary>
        public IObservable<ManipulatorCommand> Process(IObservable<ManipulatorCommand> source)
        {
            return source.Where(command => command.Kind == Kind);
        }
    }
}
