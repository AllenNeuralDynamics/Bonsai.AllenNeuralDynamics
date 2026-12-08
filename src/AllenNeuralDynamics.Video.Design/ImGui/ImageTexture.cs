using System;
using Hexa.NET.ImGui;
using OpenCV.Net;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// An OpenGL texture holding the latest image, for drawing with ImGui. Must be used from the
    /// ImGui draw callback (the frame tick), where the host's GL context is current.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Bonsai.ImGui host uses the Dear ImGui OpenGL3 backend, where a texture id is the GL
    /// texture name, and does not share GL contexts. Closing and reopening a visualizer creates a
    /// new context, so the texture remembers the context it was created in and is recreated when
    /// the current context changes (the old context took its textures with it).
    /// </para>
    /// <para>
    /// Gray images use a red texture swizzled to gray. 8 and 16-bit, and 32-bit float images
    /// upload directly; other depths are converted to 8 bits first.
    /// </para>
    /// </remarks>
    internal sealed class ImageTexture : IDisposable
    {
        int texture;
        IGraphicsContext context;
        int width;
        int height;
        PixelInternalFormat internalFormat;
        IplImage converted;
        IplImage packed;

        /// <summary>Gets the size of the uploaded image, in pixels.</summary>
        public System.Numerics.Vector2 Size => new System.Numerics.Vector2(width, height);

        /// <summary>Gets whether an image was uploaded in the current GL context.</summary>
        public bool IsValid => texture != 0 && ReferenceEquals(context, GraphicsContext.CurrentContext);

        /// <summary>Gets the reference to pass to ImGui.</summary>
        public ImTextureRef Reference
        {
            get
            {
                unsafe { return new ImTextureRef(null, new ImTextureID((ulong)texture)); }
            }
        }

        /// <summary>
        /// Uploads <paramref name="image"/>. <paramref name="rgbaOrder"/> says the channels of a
        /// 4-channel image are in R, G, B, A order (OpenCV images are B, G, R, A).
        /// </summary>
        public void Upload(IplImage image, bool rgbaOrder = false)
        {
            if (image == null) return;
            var current = GraphicsContext.CurrentContext;
            if (current == null) return;
            if (!ReferenceEquals(current, context))
            {
                // A new context (the visualizer was reopened): the old texture went with the old context.
                texture = 0;
                width = height = 0;
                context = current;
            }

            image = Normalize(image);
            if (!GetFormat(image, rgbaOrder, out var internalFormat, out var format, out var type, out var pixelBytes)) return;
            image = Pack(image, pixelBytes, out var alignment, out var rowLength);

            GL.GetInteger(GetPName.TextureBinding2D, out int previous);
            if (texture == 0)
            {
                texture = GL.GenTexture();
                GL.BindTexture(TextureTarget.Texture2D, texture);
                GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
                // Nearest when magnified, so zoomed-in pixels stay sharp.
                GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
                GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
                GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
            }
            else
            {
                GL.BindTexture(TextureTarget.Texture2D, texture);
            }

            var gray = image.Channels == 1;
            var swizzle = gray
                ? new[] { (int)All.Red, (int)All.Red, (int)All.Red, (int)All.One }
                : new[] { (int)All.Red, (int)All.Green, (int)All.Blue, image.Channels == 4 ? (int)All.Alpha : (int)All.One };
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleRgba, swizzle);

            GL.PixelStore(PixelStoreParameter.UnpackAlignment, alignment);
            GL.PixelStore(PixelStoreParameter.UnpackRowLength, rowLength);
            if (width == image.Width && height == image.Height && this.internalFormat == internalFormat)
            {
                GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, image.Width, image.Height, format, type, image.ImageData);
            }
            else
            {
                GL.TexImage2D(TextureTarget.Texture2D, 0, internalFormat, image.Width, image.Height, 0, format, type, image.ImageData);
                width = image.Width;
                height = image.Height;
                this.internalFormat = internalFormat;
            }
            // Restore the defaults the ImGui backend expects.
            GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
            GL.PixelStore(PixelStoreParameter.UnpackRowLength, 0);
            GL.BindTexture(TextureTarget.Texture2D, previous);
        }

        // Depths without a direct GL upload are scaled to 8 bits.
        IplImage Normalize(IplImage image)
        {
            if (image.Depth == IplDepth.U8 || image.Depth == IplDepth.U16 || image.Depth == IplDepth.F32) return image;
            if (converted == null || converted.Size != image.Size || converted.Channels != image.Channels)
            {
                converted?.Dispose();
                converted = new IplImage(image.Size, IplDepth.U8, image.Channels);
            }
            CV.ConvertScale(image, converted, byte.MaxValue / SaturationOverlay.FullScale(image.Depth), 0);
            return converted;
        }

        static bool GetFormat(IplImage image, bool rgbaOrder, out PixelInternalFormat internalFormat, out PixelFormat format, out PixelType type, out int pixelBytes)
        {
            int channelBytes;
            switch (image.Depth)
            {
                case IplDepth.U8: type = PixelType.UnsignedByte; channelBytes = 1; break;
                case IplDepth.U16: type = PixelType.UnsignedShort; channelBytes = 2; break;
                default: type = PixelType.Float; channelBytes = 4; break;
            }
            pixelBytes = channelBytes * image.Channels;
            switch (image.Channels)
            {
                case 1:
                    format = PixelFormat.Red;
                    internalFormat = channelBytes == 1 ? PixelInternalFormat.R8 : channelBytes == 2 ? PixelInternalFormat.R16 : PixelInternalFormat.R32f;
                    return true;
                case 3:
                    format = PixelFormat.Bgr;
                    internalFormat = channelBytes == 1 ? PixelInternalFormat.Rgb8 : channelBytes == 2 ? PixelInternalFormat.Rgb16 : PixelInternalFormat.Rgb32f;
                    return true;
                case 4:
                    format = rgbaOrder ? PixelFormat.Rgba : PixelFormat.Bgra;
                    internalFormat = channelBytes == 1 ? PixelInternalFormat.Rgba8 : channelBytes == 2 ? PixelInternalFormat.Rgba16 : PixelInternalFormat.Rgba32f;
                    return true;
                default:
                    format = PixelFormat.Red;
                    internalFormat = PixelInternalFormat.R8;
                    return false;
            }
        }

        // GL reads rows padded to 1, 2, 4 or 8 bytes, or rows of a whole number of pixels;
        // any other row stride is copied into a packed image first.
        IplImage Pack(IplImage image, int pixelBytes, out int alignment, out int rowLength)
        {
            var rowBytes = image.Width * pixelBytes;
            rowLength = 0;
            foreach (var candidate in new[] { 1, 2, 4, 8 })
            {
                if (image.WidthStep == (rowBytes + candidate - 1) / candidate * candidate)
                {
                    alignment = candidate;
                    return image;
                }
            }
            alignment = 1;
            if (image.WidthStep % pixelBytes == 0)
            {
                rowLength = image.WidthStep / pixelBytes;
                return image;
            }
            if (packed == null || packed.Size != image.Size || packed.Depth != image.Depth || packed.Channels != image.Channels)
            {
                packed?.Dispose();
                packed = new IplImage(image.Size, image.Depth, image.Channels);
            }
            CV.Copy(image, packed);
            alignment = 4;
            return packed;
        }

        /// <summary>
        /// Deletes the texture if its context is current; otherwise the context deletes it when
        /// it is destroyed.
        /// </summary>
        public void Dispose()
        {
            if (texture != 0 && ReferenceEquals(context, GraphicsContext.CurrentContext))
            {
                GL.DeleteTexture(texture);
            }
            texture = 0;
            context = null;
            converted?.Dispose();
            packed?.Dispose();
            converted = packed = null;
        }
    }
}
