using AllenNeuralDynamics.AindBehaviorServices.DataTypes;
using AllenNeuralDynamics.Core.Design;
using Bonsai;

[assembly: TypeVisualizer(typeof(SoftwareEventVisualizer), Target = typeof(SoftwareEvent))]

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Shows a stream of software events as a searchable table, with the content of the
    /// selected event.
    /// </summary>
    public class SoftwareEventVisualizer : ImGuiDialogVisualizer
    {
        readonly SoftwareEventLog log = new SoftwareEventLog();
        SoftwareEventLogView view;

        /// <inheritdoc/>
        protected override System.Drawing.Size DefaultSize => new System.Drawing.Size(720, 360);

        /// <inheritdoc/>
        public override void Load(System.IServiceProvider provider)
        {
            view = new SoftwareEventLogView(log);
            base.Load(provider);
        }

        /// <inheritdoc/>
        protected override void Receive(object value)
        {
            log.Add(value as SoftwareEvent);
        }

        /// <inheritdoc/>
        protected override void Draw()
        {
            view.Draw();
        }

        /// <inheritdoc/>
        public override void Unload()
        {
            base.Unload();
            view = null;
            log.Clear();
        }
    }
}
