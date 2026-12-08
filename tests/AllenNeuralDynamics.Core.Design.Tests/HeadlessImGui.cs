using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Hexa.NET.ImPlot;
using ImGui = Hexa.NET.ImGui.ImGui;
using ImPlot = Hexa.NET.ImPlot.ImPlot;

namespace AllenNeuralDynamics.Core.Design.Tests
{
    /// <summary>
    /// An ImGui and ImPlot context with no window or GPU, for running frames in tests.
    /// </summary>
    /// <remarks>
    /// Recoverable ImGui errors (unbalanced Begin/End, Push/Pop, ...) are collected in
    /// <see cref="Errors"/> instead of asserting.
    /// </remarks>
    sealed unsafe class HeadlessImGui : IDisposable
    {
        readonly ImGuiContextPtr context;
        readonly ImPlotContextPtr plotContext;
        readonly ErrorCallback errorCallback;
        readonly List<string> errors = new List<string>();

        public HeadlessImGui(float width = 800, float height = 600)
        {
            context = ImGui.CreateContext();
            ImGui.SetCurrentContext(context);
            ImPlot.SetImGuiContext(context);
            plotContext = ImPlot.CreateContext();
            ImPlot.SetCurrentContext(plotContext);

            errorCallback = (ctx, userData, message) => errors.Add(Marshal.PtrToStringAnsi((IntPtr)message));
            context.ErrorCallback = Marshal.GetFunctionPointerForDelegate(errorCallback).ToPointer();

            var io = ImGui.GetIO();
            io.DisplaySize = new Vector2(width, height);
            io.DeltaTime = 1f / 60f;
            io.IniFilename = null;
            io.ConfigErrorRecoveryEnableAssert = false;
            io.ConfigErrorRecoveryEnableTooltip = false;
            // Like the OpenGL backend: the font atlas may grow during a frame.
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        }

        /// <summary>Gets the recoverable errors raised so far.</summary>
        public IReadOnlyList<string> Errors => errors;

        /// <summary>Runs one frame, calling <paramref name="draw"/> inside a window filling the display.</summary>
        public void Frame(Action draw)
        {
            ImGui.SetCurrentContext(context);
            ImPlot.SetCurrentContext(plotContext);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
            ImGui.Begin("Test", ImGuiWindowFlags.NoDecoration);
            draw();
            ImGui.End();
            ImGui.Render();
        }

        /// <summary>Runs <paramref name="count"/> frames.</summary>
        public void Frames(int count, Action draw)
        {
            for (int i = 0; i < count; i++) Frame(draw);
        }

        public void Dispose()
        {
            AindImGuiStyle.Forget((IntPtr)context.Handle);
            ImPlot.SetCurrentContext(null);
            ImPlot.DestroyContext(plotContext);
            ImGui.SetCurrentContext(null);
            ImGui.DestroyContext(context);
            GC.KeepAlive(errorCallback);
        }
    }
}
