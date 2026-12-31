using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;
using static TedToolkit.Hexa.Rendering.SDL3.GpuDevice;

namespace TedToolkit.Hexa.Rendering.SDL3;

/// <summary>Reusable SDL texture with a GPU color attachment and private depth buffer.</summary>
public sealed unsafe partial class GpuTarget : RenderTarget
{
    private readonly GpuDevice _device;
    private SDLGPUTexturePtr _color, _depth, _scene, _tokens;
    private Vector2 _texel;

    /// <summary>Total composites including selection-only changes.</summary>
    public long CompositeCount { get; private set; }

    /// <summary>Borrowed SDL texture. Valid from Begin until resize or disposal.</summary>
    public SDLTexturePtr Texture { get; private set; }

    /// <summary>Bytes submitted in camera, lighting and composite uniforms.</summary>
    public long UniformBytes { get; private set; }

    internal GpuTarget(GpuDevice device) : base(device.MeshOwner) => _device = device;

    /// <inheritdoc/>
    protected override void Resize(int width, int height)
    {
        var texture = SDL.CreateTexture(_device.Renderer, ColorFormat, SDLTextureAccess.Target, width, height);
        Check(!texture.IsNull);
        SDLGPUTexturePtr scene = default, depth = default;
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
            depth = SDL.CreateGPUTexture(_device.Handle, &info);
            Check(!depth.IsNull);
            info.Format = SDL.GetGPUTextureFormatFromPixelFormat(ColorFormat);
            info.Usage = (uint)(SDLGPUTextureUsageFlags.ColorTarget | SDLGPUTextureUsageFlags.Sampler);
            scene = SDL.CreateGPUTexture(_device.Handle, &info);
            Check(!scene.IsNull);
            info.Format = SDLGPUTextureFormat.R32Float;
            var tokens = SDL.CreateGPUTexture(_device.Handle, &info);
            Check(!tokens.IsNull);
            FreeAttachments();
            _texel = new(1f / width, 1f / height);
            _scene = scene;
            _tokens = tokens;
            Texture = texture;
            _color = color;
            _depth = depth;
        }
        catch
        {
            if (!depth.IsNull) SDL.ReleaseGPUTexture(_device.Handle, depth);
            if (!scene.IsNull) SDL.ReleaseGPUTexture(_device.Handle, scene);
            SDL.DestroyTexture(texture);
            throw;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Camera
    {
        public Matrix4x4 Clip;
        public Vector4 Eye;
    }

    /// <inheritdoc/>
    protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
    {
        if (InstancesChanged) Prepare(draws);
        var commands = SDL.AcquireGPUCommandBuffer(_device.Handle);
        Check(!commands.IsNull);
        var colors = stackalloc SDLGPUColorTargetInfo[2];
        colors[0] = new()
        {
            Texture = _scene, LoadOp = SDLGPULoadOp.Clear, StoreOp = SDLGPUStoreOp.Store,
            ClearColor = new() { R = background.X, G = background.Y, B = background.Z, A = background.W },
        };
        colors[1] = new() { Texture = _tokens, LoadOp = SDLGPULoadOp.Clear, StoreOp = SDLGPUStoreOp.Store };
        var depth = new SDLGPUDepthStencilTargetInfo
        {
            Texture = _depth, ClearDepth = 1, LoadOp = SDLGPULoadOp.Clear, StoreOp = SDLGPUStoreOp.DontCare,
            StencilLoadOp = SDLGPULoadOp.DontCare, StencilStoreOp = SDLGPUStoreOp.DontCare,
        };
        var pass = SDL.BeginGPURenderPass(commands, colors, 2, &depth);
        if (pass.IsNull)
        {
            SDL.CancelGPUCommandBuffer(commands);
            Check(false);
        }

        // The inverse projection maps the negative clip Z direction to the
        // homogeneous eye point (perspective) or eye direction (orthographic).
        Matrix4x4.Invert(camera, out var unproject);
        var eye = -new Vector4(unproject.M31, unproject.M32, unproject.M33, unproject.M34);
        var frame = new Camera { Clip = camera, Eye = eye };
        SDL.PushGPUVertexUniformData(commands, 0, &frame, (uint)sizeof(Camera));
        var env = (GpuEnvironment?)Lights.Map ?? _device.Empty;
        // Slot 0 contains the active count, fill and exposure, followed by packed lights.
        const int headerSize = 16;
        var bytes = headerSize + MaxLights * sizeof(Light);
        var block = stackalloc byte[bytes];
        new Span<byte>(block, bytes).Clear();
        *(Vector4*)block = new(Emitters.Length, Lights.Environment, Lights.Exposure, env.Levels);
        Emitters.CopyTo(new Span<Light>(block + headerSize, Emitters.Length));
        SDL.PushGPUFragmentUniformData(commands, 0, block, (uint)bytes);
        var bindings = stackalloc SDLGPUBufferBinding[2];
        var images = stackalloc SDLGPUTextureSamplerBinding[6];
        images[3] = new() { Texture = env.Diffuse, Sampler = _device.Clamp };
        images[4] = new() { Texture = env.Specular, Sampler = _device.Clamp };
        images[5] = new() { Texture = env.Lut, Sampler = _device.Clamp };
        foreach (ref readonly var batch in CollectionsMarshal.AsSpan(_batches))
        {
            var mesh = batch.Mesh;
            SDL.BindGPUGraphicsPipeline(pass, mesh.HasUV ? _device.UvPipeline : _device.Pipeline);
            images[0] = new() { Texture = batch.Maps.Color, Sampler = _device.Repeat };
            images[1] = new() { Texture = batch.Maps.Normal, Sampler = _device.Repeat };
            images[2] = new() { Texture = batch.Maps.Orm, Sampler = _device.Repeat };
            SDL.BindGPUFragmentSamplers(pass, 0, images, 6);
            bindings[0] = new() { Buffer = mesh.Vertices };
            bindings[1] = new() { Buffer = _buffer, Offset = (uint)(batch.Start * sizeof(Instance)) };
            var index = new SDLGPUBufferBinding { Buffer = mesh.Indices };
            SDL.BindGPUVertexBuffers(pass, 0, bindings, 2);
            SDL.BindGPUIndexBuffer(pass, &index, SDLGPUIndexElementSize.Indexelementsize32);
            SDL.DrawGPUIndexedPrimitives(pass, mesh.Count, (uint)batch.Count, 0, 0, 0);
        }
        SDL.EndGPURenderPass(pass);
        Check(SDL.SubmitGPUCommandBuffer(commands));
        UniformBytes += sizeof(Camera) + bytes;
    }

    /// <inheritdoc/>
    protected override void Composite(int first, int last, Vector4 color, float width)
    {
        var commands = SDL.AcquireGPUCommandBuffer(_device.Handle);
        Check(!commands.IsNull);
        var target = new SDLGPUColorTargetInfo { Texture = _color, LoadOp = SDLGPULoadOp.DontCare, StoreOp = SDLGPUStoreOp.Store };
        var pass = SDL.BeginGPURenderPass(commands, &target, 1, (SDLGPUDepthStencilTargetInfo*)null);
        if (pass.IsNull)
        {
            SDL.CancelGPUCommandBuffer(commands);
            Check(false);
        }
        SDL.BindGPUGraphicsPipeline(pass, _device.OverlayPipeline);
        var inputs = stackalloc SDLGPUTextureSamplerBinding[]
        {
            new() { Texture = _scene, Sampler = _device.Nearest },
            new() { Texture = _tokens, Sampler = _device.Nearest },
        };
        SDL.BindGPUFragmentSamplers(pass, 0, inputs, 2);
        var options = stackalloc Vector4[] { new(first, last, width, 0), color, new(_texel, 0, 0) };
        SDL.PushGPUFragmentUniformData(commands, 0, options, (uint)(3 * sizeof(Vector4)));
        SDL.DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL.EndGPURenderPass(pass);
        Check(SDL.SubmitGPUCommandBuffer(commands));
        UniformBytes += 3 * sizeof(Vector4);
        CompositeCount++;
    }

    private void FreeAttachments()
    {
        if (!Texture.IsNull) SDL.DestroyTexture(Texture);
        if (!_tokens.IsNull) SDL.ReleaseGPUTexture(_device.Handle, _tokens);
        if (!_scene.IsNull) SDL.ReleaseGPUTexture(_device.Handle, _scene);
        if (!_depth.IsNull) SDL.ReleaseGPUTexture(_device.Handle, _depth);
    }

    /// <inheritdoc/>
    protected override void Release()
    {
        FreeAttachments();
        FreeStream();
        _groups.Clear();
        _batches.Clear();
        Texture = default;
        _device.Untrack(this);
    }
}
