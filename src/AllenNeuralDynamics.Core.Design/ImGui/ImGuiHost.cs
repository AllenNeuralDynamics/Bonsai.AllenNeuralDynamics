using System;
using System.Windows.Forms;
using Bonsai.ImGui.Design;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Helpers for the WinForms control hosting a Dear ImGui context.
    /// </summary>
    static class ImGuiHost
    {
        /// <summary>Finds the first <see cref="ImGuiControl"/> under <paramref name="root"/>, or null.</summary>
        public static ImGuiControl FindControl(Control root)
        {
            if (root == null) return null;
            if (root is ImGuiControl control) return control;
            foreach (Control child in root.Controls)
            {
                var found = FindControl(child);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>
        /// Clears the style record of the ImGui context of <paramref name="control"/> when the
        /// control is destroyed, so a later context at the same address is styled again.
        /// </summary>
        public static unsafe void ForgetStyleOnDestroy(ImGuiControl control)
        {
            var context = IntPtr.Zero;
            control.Configure += (sender, e) => context = (IntPtr)Hexa.NET.ImGui.ImGui.GetCurrentContext().Handle;
            control.HandleDestroyed += (sender, e) =>
            {
                if (context != IntPtr.Zero) AindImGuiStyle.Forget(context);
            };
        }

        /// <summary>
        /// Sets whether buffer swaps wait for the monitor refresh. The GL context of
        /// <paramref name="control"/> must be current (as it is in its Configure and Render events).
        /// </summary>
        public static void SetVSync(ImGuiControl control, bool enabled)
        {
            // Drivers differ in their default, so the interval is always set explicitly.
            control.Context.SwapInterval = enabled ? 1 : 0;
        }
    }
}
