using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;
using static TedToolkit.Hexa.Rendering.SDL3.GpuDevice;

namespace TedToolkit.Hexa.Rendering.SDL3;

/// <summary>Reusable SDL texture with a GPU color attachment and private depth buffer.</summary>
public sealed unsafe class GpuTarget : RenderTarget
{
    private readonly GpuDevice _device;
    private SDLGPUTexturePtr _color, _depth;

    /// <summary>Borrowed SDL texture. Valid from Begin until resize or disposal.</summary>
    public SDLTexturePtr Texture { get; private set; }

    internal GpuTarget(GpuDevice device) : base(device.MeshOwner) => _device = device;

    /// <inheritdoc/>
    protected override void Resize(int width, int height)
    {
        var texture = SDL.CreateTexture(_device.Renderer, ColorFormat, SDLTextureAccess.Target, width, height);
        Check(!texture.IsNull);
        try
        {
            SDLGPUTexturePtr color;
            fixed (byte* key = "SDL.texture.gpu.texture"u8)
                color = (SDLGPUTexture*)SDL.GetPointerProperty(SDL.GetTextureProperties(texture), key, null);
            Check(!color.IsNull);
            var info = new SDLGPUTextureCreateInfo
            {
                Type = SDLGPUTextureType.Texturetype2D, Format = DepthFormat,
                Width = (uint)width, Height = (uint)height, LayerCountOrDepth = 1, NumLevels = 1,
                Usage = (uint)SDLGPUTextureUsageFlags.DepthStencilTarget,
            };
            var depth = SDL.CreateGPUTexture(_device.Handle, &info);
            Check(!depth.IsNull);
            FreeAttachments();
            Texture = texture;
            _color = color;
            _depth = depth;
        }
        catch
        {
            SDL.DestroyTexture(texture);
            throw;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Instance
    {
        public Matrix4x4 Clip, Normal, World;
        public Vector4 Eye, Tint, Factors;
    }

    /// <inheritdoc/>
    protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
    {
        var commands = SDL.AcquireGPUCommandBuffer(_device.Handle);
        Check(!commands.IsNull);
        var color = new SDLGPUColorTargetInfo
        {
            Texture = _color, LoadOp = SDLGPULoadOp.Clear, StoreOp = SDLGPUStoreOp.Store,
            ClearColor = new() { R = background.X, G = background.Y, B = background.Z, A = background.W },
        };
        var depth = new SDLGPUDepthStencilTargetInfo
        {
            Texture = _depth, ClearDepth = 1, LoadOp = SDLGPULoadOp.Clear, StoreOp = SDLGPUStoreOp.DontCare,
            StencilLoadOp = SDLGPULoadOp.DontCare, StencilStoreOp = SDLGPUStoreOp.DontCare,
        };
        var pass = SDL.BeginGPURenderPass(commands, &color, 1, &depth);
        if (pass.IsNull)
        {
            SDL.CancelGPUCommandBuffer(commands);
            Check(false);
        }
        SDL.BindGPUGraphicsPipeline(pass, _device.Pipeline);
        // The inverse projection maps the negative clip Z direction to the
        // homogeneous eye point (perspective) or eye direction (orthographic).
        Matrix4x4.Invert(camera, out var unproject);
        var eye = -new Vector4(unproject.M31, unproject.M32, unproject.M33, unproject.M34);
        // Slot 0 contains the active count, fill and exposure, followed by packed lights.
        const int headerSize = 16;
        var bytes = headerSize + MaxLights * sizeof(Light);
        var block = stackalloc byte[bytes];
        new Span<byte>(block, bytes).Clear();
        *(Vector4*)block = new(Emitters.Length, Lights.Environment, Lights.Exposure, 0);
        Emitters.CopyTo(new Span<Light>(block + headerSize, Emitters.Length));
        SDL.PushGPUFragmentUniformData(commands, 0, block, (uint)bytes);
        foreach (ref readonly var draw in draws)
        {
            var mesh = (GpuMesh)draw.Mesh;
            var vertex = new SDLGPUBufferBinding { Buffer = mesh.Vertices };
            var index = new SDLGPUBufferBinding { Buffer = mesh.Indices };
            SDL.BindGPUVertexBuffers(pass, 0, &vertex, 1);
            SDL.BindGPUIndexBuffer(pass, &index, SDLGPUIndexElementSize.Indexelementsize32);
            var instance = new Instance
            {
                Clip = draw.Transform * camera,
                Normal = Matrix4x4.Invert(draw.Transform, out var inverse)
                    ? Matrix4x4.Transpose(inverse) : Matrix4x4.Identity,
                World = draw.Transform,
                Eye = eye,
                Tint = new(draw.Surface.BaseColor, draw.Surface.IsPhysical ? 1 : 0),
                Factors = new(draw.Surface.Metallic, draw.Surface.Roughness, 0, 0),
            };
            SDL.PushGPUVertexUniformData(commands, 0, &instance, (uint)sizeof(Instance));
            SDL.DrawGPUIndexedPrimitives(pass, mesh.Count, 1, 0, 0, 0);
        }
        SDL.EndGPURenderPass(pass);
        Check(SDL.SubmitGPUCommandBuffer(commands));
    }

    private void FreeAttachments()
    {
        if (!Texture.IsNull) SDL.DestroyTexture(Texture);
        if (!_depth.IsNull) SDL.ReleaseGPUTexture(_device.Handle, _depth);
    }

    /// <inheritdoc/>
    protected override void Release()
    {
        FreeAttachments();
        Texture = default;
        _device.Untrack(this);
    }
}
