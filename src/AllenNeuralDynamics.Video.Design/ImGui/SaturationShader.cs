using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// Draws the saturation overlay on the GPU: an ImGui draw callback swaps the backend's shader
    /// for a threshold shader for one image draw command, then a second callback restores it.
    /// No CPU work per pixel, no extra buffers, no second texture.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The same idea as the fragment shader of the WinForms <c>IplImageSaturationVisualizer</c>,
    /// adapted to the Dear ImGui OpenGL3 backend: our program reuses the backend's vertex layout
    /// (attribute locations queried from its program) and projection matrix (read from its
    /// uniform), so the image quad is drawn exactly as ImGui would, but colored by the shader.
    /// </para>
    /// <para>
    /// The callbacks run inside the backend's render pass on the UI thread, with the host's GL
    /// context current. Programs are cached per context (contexts are not shared). If the shader
    /// cannot be built, <see cref="IsAvailable"/> turns false and the caller falls back to the CPU overlay.
    /// </para>
    /// </remarks>
    internal static class SaturationShader
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Parameters
        {
            public float Low;
            public float High;
            public float Opacity;
        }

        sealed class Program
        {
            public int Handle;
            public int BackendProgram;
            public int BackendProjMtx;
            public int ProjMtx;
            public int Texture;
            public int Low;
            public int High;
            public int Opacity;
        }

        // Kept alive for the native callbacks: ImGui stores only the function pointers.
        static readonly ImDrawCallback BeginCallback = Begin;
        static readonly ImDrawCallback EndCallback = End;
        static readonly Dictionary<IGraphicsContext, Program> Programs = new Dictionary<IGraphicsContext, Program>();
        static readonly float[] Projection = new float[16];
        static int previousProgram;
        static bool failed;

        /// <summary>Gets whether the shader works in this process (false after a build failure).</summary>
        public static bool IsAvailable => !failed;

        /// <summary>
        /// Gets the thresholds in the units the shader sees: normalized for integer textures,
        /// raw for float ones. Integer thresholds are moved half a step outwards so exact values
        /// (for example 255 in an 8-bit image) compare reliably.
        /// </summary>
        public static Parameters Normalize(double low, double high, float opacity, double fullScale, bool integer)
        {
            var scale = integer ? fullScale : 1.0;
            var half = integer ? 0.5 : 0.0;
            return new Parameters
            {
                Low = (float)((low + half) / scale),
                High = (float)((high - half) / scale),
                Opacity = Math.Max(0, Math.Min(1, opacity))
            };
        }

        /// <summary>
        /// Draws <paramref name="texture"/> as a quad with the saturation overlay applied.
        /// </summary>
        public static unsafe void AddImageQuad(ImDrawListPtr draw, ImTextureRef texture, Parameters parameters,
            System.Numerics.Vector2 p1, System.Numerics.Vector2 p2, System.Numerics.Vector2 p3, System.Numerics.Vector2 p4,
            System.Numerics.Vector2 uv1, System.Numerics.Vector2 uv2, System.Numerics.Vector2 uv3, System.Numerics.Vector2 uv4, uint color)
        {
            // ImGui copies the parameters into the command (1.92), so a stack value is fine.
            draw.AddCallback(BeginCallback, &parameters, (UIntPtr)sizeof(Parameters));
            draw.AddImageQuad(texture, p1, p2, p3, p4, uv1, uv2, uv3, uv4, color);
            draw.AddCallback(EndCallback, null);
        }

        static unsafe void Begin(IntPtr parentList, IntPtr cmd)
        {
            try
            {
                GL.GetInteger(GetPName.CurrentProgram, out previousProgram);
                var program = GetProgram(previousProgram);
                if (program == null) return;

                var command = (ImDrawCmd*)cmd;
                var parameters = *(Parameters*)command->UserCallbackData;
                GL.GetUniform(previousProgram, program.BackendProjMtx, Projection);
                GL.UseProgram(program.Handle);
                GL.UniformMatrix4(program.ProjMtx, 1, false, Projection);
                GL.Uniform1(program.Texture, 0);
                GL.Uniform1(program.Low, parameters.Low);
                GL.Uniform1(program.High, parameters.High);
                GL.Uniform1(program.Opacity, parameters.Opacity);
            }
            catch (Exception)
            {
                failed = true;
            }
        }

        static void End(IntPtr parentList, IntPtr cmd)
        {
            // Restore the backend's program; everything else (vertex array, blending, texture
            // binding per command) is untouched by Begin.
            if (previousProgram != 0) GL.UseProgram(previousProgram);
        }

        static Program GetProgram(int backendProgram)
        {
            var context = GraphicsContext.CurrentContext;
            if (context == null || backendProgram == 0 || failed) return null;
            if (Programs.TryGetValue(context, out var program) && program.BackendProgram == backendProgram) return program;
            if (program != null) GL.DeleteProgram(program.Handle);

            program = Build(backendProgram);
            if (program == null)
            {
                failed = true;
                Programs.Remove(context);
                return null;
            }
            Programs[context] = program;
            return program;
        }

        static Program Build(int backendProgram)
        {
            var projection = GL.GetUniformLocation(backendProgram, "ProjMtx");
            var position = GL.GetAttribLocation(backendProgram, "Position");
            var uv = GL.GetAttribLocation(backendProgram, "UV");
            var color = GL.GetAttribLocation(backendProgram, "Color");
            if (projection < 0 || position < 0 || uv < 0 || color < 0) return null;

            var version = GlslVersion();
            var vertex = Compile(ShaderType.VertexShader, version + VertexSource);
            var fragment = Compile(ShaderType.FragmentShader, version + FragmentSource);
            if (vertex == 0 || fragment == 0)
            {
                if (vertex != 0) GL.DeleteShader(vertex);
                if (fragment != 0) GL.DeleteShader(fragment);
                return null;
            }

            var handle = GL.CreateProgram();
            GL.AttachShader(handle, vertex);
            GL.AttachShader(handle, fragment);
            // Same attribute locations as the backend, so its vertex array feeds our program.
            GL.BindAttribLocation(handle, position, "Position");
            GL.BindAttribLocation(handle, uv, "UV");
            GL.BindAttribLocation(handle, color, "Color");
            GL.BindFragDataLocation(handle, 0, "Out_Color");
            GL.LinkProgram(handle);
            GL.DeleteShader(vertex);
            GL.DeleteShader(fragment);
            GL.GetProgram(handle, GetProgramParameterName.LinkStatus, out int linked);
            if (linked == 0)
            {
                GL.DeleteProgram(handle);
                return null;
            }

            return new Program
            {
                Handle = handle,
                BackendProgram = backendProgram,
                BackendProjMtx = projection,
                ProjMtx = GL.GetUniformLocation(handle, "ProjMtx"),
                Texture = GL.GetUniformLocation(handle, "Texture"),
                Low = GL.GetUniformLocation(handle, "Low"),
                High = GL.GetUniformLocation(handle, "High"),
                Opacity = GL.GetUniformLocation(handle, "Opacity")
            };
        }

        // GLSL 1.30 works on 3.0+ compatibility contexts; core contexts need 1.50 or later.
        static string GlslVersion()
        {
            GL.GetInteger(GetPName.MajorVersion, out int major);
            GL.GetInteger(GetPName.MinorVersion, out int minor);
            return major > 3 || (major == 3 && minor >= 3) ? "#version 330\n" : "#version 130\n";
        }

        static int Compile(ShaderType type, string source)
        {
            var shader = GL.CreateShader(type);
            GL.ShaderSource(shader, source);
            GL.CompileShader(shader);
            GL.GetShader(shader, ShaderParameter.CompileStatus, out int compiled);
            if (compiled != 0) return shader;
            GL.DeleteShader(shader);
            return 0;
        }

        const string VertexSource = @"
uniform mat4 ProjMtx;
in vec2 Position;
in vec2 UV;
in vec4 Color;
out vec2 Frag_UV;
out vec4 Frag_Color;
void main()
{
    Frag_UV = UV;
    Frag_Color = Color;
    gl_Position = ProjMtx * vec4(Position.xy, 0, 1);
}
";

        // Gray textures are swizzled to (r, r, r, 1), so the luma below equals r for them.
        const string FragmentSource = @"
uniform sampler2D Texture;
uniform float Low;
uniform float High;
uniform float Opacity;
in vec2 Frag_UV;
in vec4 Frag_Color;
out vec4 Out_Color;
void main()
{
    vec4 color = Frag_Color * texture(Texture, Frag_UV.st);
    float level = dot(color.rgb, vec3(0.299, 0.587, 0.114));
    vec3 paint = level >= High ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 0.0, 1.0);
    float amount = (level >= High || level <= Low) ? Opacity : 0.0;
    Out_Color = vec4(mix(color.rgb, paint, amount), color.a);
}
";
    }
}
