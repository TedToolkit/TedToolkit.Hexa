using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

internal sealed class GpuMaps(GpuDevice device) : MaterialMaps(device.MeshOwner)
{
    internal SDLGPUTexturePtr Color, Normal, Orm;
    protected override void Release() => device.ReleaseImages(this, Color, Normal, Orm);
}

internal sealed class GpuEnvironment(GpuDevice device) : EnvironmentMap(device.MeshOwner)
{
    internal SDLGPUTexturePtr Diffuse, Specular, Lut;
    internal int Levels;
    protected override void Release() => device.ReleaseImages(this, Diffuse, Specular, Lut);
}

public sealed unsafe partial class GpuDevice
{
    internal void ReleaseImages(ImageSet owner, SDLGPUTexturePtr a, SDLGPUTexturePtr b, SDLGPUTexturePtr c)
    {
        if (!a.IsNull) SDL.ReleaseGPUTexture(Handle, a);
        if (!b.IsNull) SDL.ReleaseGPUTexture(Handle, b);
        if (!c.IsNull) SDL.ReleaseGPUTexture(Handle, c);
        Untrack(owner);
    }

    private SDLGPUSamplerPtr Sampler(SDLGPUSamplerAddressMode address, SDLGPUFilter filter = SDLGPUFilter.Linear)
    {
        var info = new SDLGPUSamplerCreateInfo
        {
            AddressModeU = address, AddressModeV = address, AddressModeW = address,
            MinFilter = filter, MagFilter = filter, MaxLod = 32,
            MipmapMode = filter == SDLGPUFilter.Linear ? SDLGPUSamplerMipmapMode.Linear : SDLGPUSamplerMipmapMode.Nearest,
        };
        var sampler = SDL.CreateGPUSampler(Handle, &info);
        Check(!sampler.IsNull);
        return sampler;
    }

    /// <summary>Upload packed RGBA8 images of equal dimensions. Only color is sRGB.</summary>
    public MaterialMaps CreateMaps(int width, int height, ReadOnlySpan<byte> baseColor,
        ReadOnlySpan<byte> normal = default, ReadOnlySpan<byte> orm = default)
    {
        EnsureAlive();
        var maps = new GpuMaps(this);
        try
        {
            maps.Color = Image(width, height, baseColor, true);
            maps.Normal = normal.IsEmpty ? Image(1, 1, [128, 128, 255, 255]) : Image(width, height, normal);
            maps.Orm = orm.IsEmpty ? Image(1, 1, [255, 255, 255, 255]) : Image(width, height, orm);
            _resources.Add(maps);
            return maps;
        }
        catch { maps.Dispose(); throw; }
    }

    /// <summary>Load base color, optional tangent-space normal and optional packed ORM PNGs.</summary>
    public MaterialMaps LoadMaps(string baseColor, string? normal = null, string? orm = null)
    {
        EnsureAlive();
        var maps = new GpuMaps(this);
        try
        {
            maps.Color = Png(baseColor, true);
            maps.Normal = normal is null ? Image(1, 1, [128, 128, 255, 255]) : Png(normal);
            maps.Orm = orm is null ? Image(1, 1, [255, 255, 255, 255]) : Png(orm);
            _resources.Add(maps);
            return maps;
        }
        catch { maps.Dispose(); throw; }
    }

    /// <summary>Load diffuse and specular RGBA16F KTX cubes and a linear brdf.png from one folder.</summary>
    public EnvironmentMap LoadEnvironment(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        EnsureAlive();
        return CreateEnvironment(directory);
    }

    private GpuEnvironment CreateEnvironment(string? directory)
    {
        var env = new GpuEnvironment(this);
        try
        {
            env.Diffuse = Cube(directory, "diffuse", out _);
            env.Specular = Cube(directory, "specular", out env.Levels);
            env.Lut = directory is null ? Image(1, 1, [0, 0, 0, 0]) : Png(Path.Combine(directory, "brdf.png"));
            _resources.Add(env);
            return env;
        }
        catch { env.Dispose(); throw; }
    }

    private SDLGPUTexturePtr Png(string path, bool srgb = false)
    {
        var image = SDL.LoadPNG(path);
        Check(!image.IsNull);
        try
        {
            var rgba = SDL.ConvertSurface(image, SDLPixelFormat.Rgba32);
            Check(!rgba.IsNull);
            try
            {
                int stride = checked(rgba.W * 4);
                byte[] data = new byte[checked(stride * rgba.H)];
                for (int y = 0; y < rgba.H; y++)
                    new ReadOnlySpan<byte>((byte*)rgba.Pixels + y * rgba.Pitch, stride).CopyTo(data.AsSpan(y * stride));
                return Image(rgba.W, rgba.H, data, srgb);
            }
            finally { SDL.DestroySurface(rgba); }
        }
        finally { SDL.DestroySurface(image); }
    }

    private SDLGPUTexturePtr Image(int width, int height, ReadOnlySpan<byte> bytes, bool srgb = false)
    {
        if (width <= 0 || height <= 0 || bytes.Length != checked(width * height * 4))
            throw new ArgumentException("Expected one RGBA8 texel per pixel.");
        var format = srgb ? SDLGPUTextureFormat.R8G8B8A8UnormSrgb : SDLGPUTextureFormat.R8G8B8A8Unorm;
        var texture = Sampled(width, height, format);
        try { WriteImage(texture, width, height, bytes); return texture; }
        catch { SDL.ReleaseGPUTexture(Handle, texture); throw; }
    }

    private SDLGPUTexturePtr Cube(string? directory, string name, out int levels)
    {
        var data = directory is null ? null : new CubeData(Path.Combine(directory, name));
        levels = data?.Offsets.Length ?? 0;
        int size = data?.Size ?? 1;
        var texture = Sampled(size, size, SDLGPUTextureFormat.R16G16B16A16Float, true, Math.Max(1, levels));
        try
        {
            if (data is not null)
                for (int i = 0; i < levels; ++i)
                {
                    int side = size >> i;
                    WriteImage(texture, side, side, data.Bytes.AsSpan(data.Offsets[i], side * side * 8 * 6), i, 6);
                }
            return texture;
        }
        catch { SDL.ReleaseGPUTexture(Handle, texture); throw; }
    }

    private SDLGPUTexturePtr Sampled(int width, int height, SDLGPUTextureFormat format, bool cube = false, int levels = 1)
    {
        var info = new SDLGPUTextureCreateInfo
        {
            Type = cube ? SDLGPUTextureType.Cube : SDLGPUTextureType.Texturetype2D, Format = format,
            Width = (uint)width, Height = (uint)height, LayerCountOrDepth = cube ? 6u : 1u, NumLevels = (uint)levels,
            Usage = (uint)SDLGPUTextureUsageFlags.Sampler,
        };
        var texture = SDL.CreateGPUTexture(Handle, &info);
        Check(!texture.IsNull);
        return texture;
    }

    private void WriteImage(SDLGPUTexturePtr texture, int width, int height, ReadOnlySpan<byte> bytes, int mip = 0, int layers = 1)
    {
        var info = new SDLGPUTransferBufferCreateInfo { Size = (uint)bytes.Length, Usage = SDLGPUTransferBufferUsage.Upload };
        var staging = SDL.CreateGPUTransferBuffer(Handle, &info);
        Check(!staging.IsNull);
        try
        {
            var mapped = SDL.MapGPUTransferBuffer(Handle, staging, false);
            Check(mapped != null);
            bytes.CopyTo(new Span<byte>(mapped, bytes.Length));
            SDL.UnmapGPUTransferBuffer(Handle, staging);
            var commands = SDL.AcquireGPUCommandBuffer(Handle);
            Check(!commands.IsNull);
            var pass = SDL.BeginGPUCopyPass(commands);
            if (pass.IsNull)
            {
                SDL.CancelGPUCommandBuffer(commands);
                Check(false);
            }
            for (int layer = 0; layer < layers; ++layer)
            {
                var source = new SDLGPUTextureTransferInfo
                {
                    TransferBuffer = staging, Offset = (uint)(layer * (bytes.Length / layers)),
                    PixelsPerRow = (uint)width, RowsPerLayer = (uint)height,
                };
                var region = new SDLGPUTextureRegion
                {
                    Texture = texture, MipLevel = (uint)mip, Layer = (uint)layer,
                    W = (uint)width, H = (uint)height, D = 1,
                };
                SDL.UploadToGPUTexture(pass, &source, &region, false);
            }
            SDL.EndGPUCopyPass(pass);
            Check(SDL.SubmitGPUCommandBuffer(commands));
        }
        finally { SDL.ReleaseGPUTransferBuffer(Handle, staging); }
    }
}
