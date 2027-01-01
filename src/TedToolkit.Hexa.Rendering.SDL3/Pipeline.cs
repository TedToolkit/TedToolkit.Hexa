using System.Numerics;
using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

public sealed unsafe partial class GpuDevice
{
    internal const SDLPixelFormat ColorFormat = SDLPixelFormat.Rgba32;
    internal const SDLGPUTextureFormat DepthFormat = SDLGPUTextureFormat.D32Float;

    private SDLGPUGraphicsPipelinePtr CreatePipeline(bool uv = false, bool overlay = false)
    {
        var vert = LoadShader(SDLGPUShaderStage.Vertex, uv, overlay);
        SDLGPUShaderPtr frag = default;
        try
        {
            frag = LoadShader(SDLGPUShaderStage.Fragment, false, overlay);
            var streams = stackalloc SDLGPUVertexBufferDescription[]
            {
                new() { Pitch = (uint)sizeof(Vertex) + (uv ? (uint)sizeof(Vector2) : 0) },
                new() { Slot = 1, Pitch = (uint)sizeof(Instance), InputRate = SDLGPUVertexInputRate.Instance },
            };
            var attributes = stackalloc SDLGPUVertexAttribute[11];
            attributes[0] = new() { Format = SDLGPUVertexElementFormat.Float3 };
            attributes[1] = new() { Location = 1, Format = SDLGPUVertexElementFormat.Float3, Offset = (uint)sizeof(Vector3) };
            if (uv) attributes[2] = new() { Location = 2, Format = SDLGPUVertexElementFormat.Float2, Offset = (uint)sizeof(Vertex) };
            uint count = uv ? 3u : 2u;
            for (uint i = 0; i < sizeof(Instance) / sizeof(Vector4); i++, count++)
                attributes[count] = new()
                {
                    Location = count, BufferSlot = 1, Format = SDLGPUVertexElementFormat.Float4,
                    Offset = i * (uint)sizeof(Vector4),
                };
            var colors = stackalloc SDLGPUColorTargetDescription[]
            {
                new() { Format = SDL.GetGPUTextureFormatFromPixelFormat(ColorFormat) },
                new() { Format = SDLGPUTextureFormat.R32Float },
            };
            var info = new SDLGPUGraphicsPipelineCreateInfo
            {
                VertexShader = vert,
                FragmentShader = frag,
                PrimitiveType = SDLGPUPrimitiveType.Trianglelist,
                VertexInputState = overlay ? default : new()
                {
                    VertexBufferDescriptions = streams, NumVertexBuffers = 2,
                    VertexAttributes = attributes, NumVertexAttributes = count,
                },
                RasterizerState = new() { EnableDepthClip = 1 },
                DepthStencilState = overlay ? default : new()
                {
                    CompareOp = SDLGPUCompareOp.Less, EnableDepthTest = 1, EnableDepthWrite = 1,
                },
                TargetInfo = new()
                {
                    ColorTargetDescriptions = colors, NumColorTargets = overlay ? 1u : 2u,
                    DepthStencilFormat = DepthFormat, HasDepthStencilTarget = (byte)(overlay ? 0 : 1),
                },
            };
            var pipeline = SDL.CreateGPUGraphicsPipeline(Handle, &info);
            Check(!pipeline.IsNull);
            return pipeline;
        }
        finally
        {
            if (!frag.IsNull) SDL.ReleaseGPUShader(Handle, frag);
            SDL.ReleaseGPUShader(Handle, vert);
        }
    }

    private (SDLGPUShaderFormat, byte[]) ReadShader(string stem, string metalFile, bool uv = false)
    {
        var formats = (SDLGPUShaderFormat)SDL.GetGPUShaderFormats(Handle);
        var (format, name) = formats switch
        {
            _ when formats.HasFlag(SDLGPUShaderFormat.Spirv) => (SDLGPUShaderFormat.Spirv, $"{stem}.spv"),
            _ when formats.HasFlag(SDLGPUShaderFormat.Dxil) => (SDLGPUShaderFormat.Dxil, $"{stem}.dxil"),
            _ when formats.HasFlag(SDLGPUShaderFormat.Msl) => (SDLGPUShaderFormat.Msl, metalFile),
            _ => throw new NotSupportedException($"Unsupported shader formats {formats}."),
        };
        var type = typeof(GpuDevice);
        using var stream = type.Assembly.GetManifestResourceStream(type, $"Shaders.{name}")
            ?? throw new InvalidOperationException($"Missing shader {name}.");
        byte[] code;
        if (format == SDLGPUShaderFormat.Msl)
        {
            using var include = type.Assembly.GetManifestResourceStream(type, "Shaders.Lighting.hlsli")
                ?? throw new InvalidOperationException("Missing shared lighting source.");
            using var functions = new StreamReader(include);
            using var source = new StreamReader(stream);
            var metal = (uv ? "#define TEXTURED 1\n" : "") + source.ReadToEnd().Replace("#include \"Lighting.hlsli\"", functions.ReadToEnd());
            code = System.Text.Encoding.UTF8.GetBytes(metal + '\0');
        }
        else
        {
            code = new byte[stream.Length];
            stream.ReadExactly(code);
        }
        return (format, code);
    }

    internal const uint ScatterThreads = 64; // Scatter.hlsl numthreads

    private SDLGPUComputePipelinePtr CreateScatterPipeline()
    {
        var (format, code) = ReadShader("Scatter", "Scatter.metal");
        fixed (byte* entry = "ScatterMain"u8)
        fixed (byte* data = code)
        {
            var info = new SDLGPUComputePipelineCreateInfo
            {
                Code = data, CodeSize = (nuint)code.Length, Format = (uint)format, Entrypoint = entry,
                NumReadonlyStorageBuffers = 1, NumReadwriteStorageBuffers = 1, NumUniformBuffers = 1,
                ThreadcountX = ScatterThreads, ThreadcountY = 1, ThreadcountZ = 1,
            };
            var pipeline = SDL.CreateGPUComputePipeline(Handle, &info);
            Check(!pipeline.IsNull);
            return pipeline;
        }
    }

    private SDLGPUShaderPtr LoadShader(SDLGPUShaderStage stage, bool uv, bool overlay)
    {
        string prefix = overlay ? "Overlay" : uv ? "Uv" : "";
        var (format, code) = ReadShader($"{prefix}{stage}", overlay ? "Overlay.metal" : "Surface.metal", uv);
        var vertex = stage == SDLGPUShaderStage.Vertex;
        fixed (byte* entry = vertex ? "VertexMain"u8 : "FragmentMain"u8)
        fixed (byte* data = code)
        {
            var info = new SDLGPUShaderCreateInfo
            {
                Code = data, CodeSize = (nuint)code.Length, Format = (uint)format,
                Entrypoint = entry, Stage = stage, NumUniformBuffers = vertex && overlay ? 0u : 1u,
                NumSamplers = vertex ? 0u : overlay ? 2u : 6u,
            };
            var shader = SDL.CreateGPUShader(Handle, &info);
            Check(!shader.IsNull);
            return shader;
        }
    }
}
