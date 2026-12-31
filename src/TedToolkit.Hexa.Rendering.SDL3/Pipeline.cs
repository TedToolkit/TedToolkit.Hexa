using System.Numerics;
using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

public sealed unsafe partial class GpuDevice
{
    internal const SDLPixelFormat ColorFormat = SDLPixelFormat.Rgba32;
    internal const SDLGPUTextureFormat DepthFormat = SDLGPUTextureFormat.D32Float;

    private SDLGPUGraphicsPipelinePtr CreatePipeline()
    {
        var vert = LoadShader(SDLGPUShaderStage.Vertex);
        SDLGPUShaderPtr frag = default;
        try
        {
            frag = LoadShader(SDLGPUShaderStage.Fragment);
            var stream = new SDLGPUVertexBufferDescription { Pitch = (uint)sizeof(Vertex) };
            var attributes = stackalloc SDLGPUVertexAttribute[]
            {
                new() { Location = 0, Format = SDLGPUVertexElementFormat.Float3 },
                new() { Location = 1, Format = SDLGPUVertexElementFormat.Float3, Offset = (uint)sizeof(Vector3) },
            };
            var color = new SDLGPUColorTargetDescription { Format = SDL.GetGPUTextureFormatFromPixelFormat(ColorFormat) };
            var info = new SDLGPUGraphicsPipelineCreateInfo
            {
                VertexShader = vert,
                FragmentShader = frag,
                PrimitiveType = SDLGPUPrimitiveType.Trianglelist,
                VertexInputState = new()
                {
                    VertexBufferDescriptions = &stream, NumVertexBuffers = 1,
                    VertexAttributes = attributes, NumVertexAttributes = 2,
                },
                RasterizerState = new() { EnableDepthClip = 1 },
                DepthStencilState = new()
                {
                    CompareOp = SDLGPUCompareOp.Less, EnableDepthTest = 1, EnableDepthWrite = 1,
                },
                TargetInfo = new()
                {
                    ColorTargetDescriptions = &color, NumColorTargets = 1,
                    DepthStencilFormat = DepthFormat, HasDepthStencilTarget = 1,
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

    private SDLGPUShaderPtr LoadShader(SDLGPUShaderStage stage)
    {
        var formats = (SDLGPUShaderFormat)SDL.GetGPUShaderFormats(Handle);
        var (format, name) = formats switch
        {
            _ when formats.HasFlag(SDLGPUShaderFormat.Spirv) => (SDLGPUShaderFormat.Spirv, $"{stage}.spv"),
            _ when formats.HasFlag(SDLGPUShaderFormat.Dxil) => (SDLGPUShaderFormat.Dxil, $"{stage}.dxil"),
            _ when formats.HasFlag(SDLGPUShaderFormat.Msl) => (SDLGPUShaderFormat.Msl, "Surface.metal"),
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
            var metal = source.ReadToEnd().Replace("#include \"Lighting.hlsli\"", functions.ReadToEnd());
            code = System.Text.Encoding.UTF8.GetBytes(metal + '\0');
        }
        else
        {
            code = new byte[stream.Length];
            stream.ReadExactly(code);
        }
        var vertex = stage == SDLGPUShaderStage.Vertex;
        fixed (byte* entry = vertex ? "VertexMain"u8 : "FragmentMain"u8)
        fixed (byte* data = code)
        {
            var info = new SDLGPUShaderCreateInfo
            {
                Code = data, CodeSize = (nuint)code.Length, Format = (uint)format,
                Entrypoint = entry, Stage = stage, NumUniformBuffers = 1,
            };
            var shader = SDL.CreateGPUShader(Handle, &info);
            Check(!shader.IsNull);
            return shader;
        }
    }
}
