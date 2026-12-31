using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>One persistent panel. Keeps the previous ordered command stream for exact comparisons.</summary>
public abstract class RenderTarget : IDisposable
{
    private readonly object _owner;
    private readonly List<MeshDraw> _draws = new();
    /// <summary>Forward pass capacity including the optional preset key.</summary>
    public const int MaxLights = 64;
    private readonly Light[] _lights = new Light[MaxLights];
    private int _lightCount, _lastLights;

    /// <summary>Active emitters in GPU layout.</summary>
    protected ReadOnlySpan<Light> Emitters => _lights.AsSpan(0, _lightCount);

    private Matrix4x4 _camera;
    private Vector4 _background;
    /// <summary>Current light rig used for physical materials.</summary>
    protected Lighting Lights { get; private set; }
    private int _width, _height, _count;
    private long _sequence;
    private bool _active, _dirty = true, _disposed;

    /// <summary>Associate the panel with the device that owns its meshes.</summary>
    protected RenderTarget(object owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Successful render passes, excluding texture reuse.</summary>
    public long PassCount { get; private set; }

    /// <summary>Begin one set of declarations. Closing the scope renders changes immediately.</summary>
    public RenderFrame Begin(int width, int height, scoped in Matrix4x4 camera, Vector4 background, Lighting? lighting = null)
    {
        if (_disposed) throw new ObjectDisposedException(GetType().Name);
        if (_active) throw new InvalidOperationException("Close the previous frame first.");
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (width != _width || height != _height)
        {
            Resize(width, height);
            _width = width;
            _height = height;
            _dirty = true;
        }
        var lights = lighting ?? Lighting.Studio;
        if (lights != Lights)
        {
            if (!(lights.Environment >= 0 && lights.Exposure >= 0) ||
                !float.IsFinite(lights.Environment + lights.Exposure))
                throw new ArgumentOutOfRangeException(nameof(lighting));
            Lights = lights;
            _dirty = true;
        }
        _dirty |= _camera != camera || _background != background;
        _camera = camera;
        _background = background;
        _count = 0;
        _active = true;
        _lightCount = 0;
        _sequence++;
        if (lights.Key != default) AddLight(_sequence, lights.Key);
        return new(this, _sequence);
    }

    internal void AddLight(long sequence, in Light light)
    {
        if (!_active || sequence != _sequence) throw new InvalidOperationException("Expired frame.");
        if (light == default) return;
        if (_lightCount == MaxLights) throw new InvalidOperationException($"Exceeded {MaxLights} lights in one panel.");
        if (_lights[_lightCount] != light)
        {
            _lights[_lightCount] = light;
            _dirty = true;
        }
        _lightCount++;
    }

    internal void Add(long sequence, in MeshDraw draw)
    {
        if (!_active || sequence != _sequence) throw new InvalidOperationException("Expired frame.");
        Validate(draw.Mesh);
        if (_count == _draws.Count)
        {
            _draws.Add(draw);
            _dirty = true;
        }
        else
        {
            ref var old = ref CollectionsMarshal.AsSpan(_draws)[_count];
            if (!ReferenceEquals(old.Mesh, draw.Mesh) || old.Surface != draw.Surface || old.Transform != draw.Transform)
            {
                old = draw;
                _dirty = true;
            }
        }
        _count++;
    }

    private void Validate(Mesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (mesh.IsDisposed) throw new ObjectDisposedException(nameof(Mesh));
        if (!ReferenceEquals(mesh.Owner, _owner)) throw new ArgumentException("Mesh belongs to another device.");
    }

    internal void End(long sequence)
    {
        if (!_active || sequence != _sequence) return;
        _active = false;
        if (_count < _draws.Count)
        {
            _draws.RemoveRange(_count, _draws.Count - _count);
            _dirty = true;
        }
        _dirty |= _lastLights != _lightCount;
        _lastLights = _lightCount;
        if (!_dirty) return;
        var draws = CollectionsMarshal.AsSpan(_draws);
        foreach (ref readonly var draw in draws) Validate(draw.Mesh);
        Render(_camera, _background, draws);
        PassCount++;
        _dirty = false;
    }

    /// <summary>Allocate attachments before exposing the new frame.</summary>
    protected abstract void Resize(int width, int height);

    /// <summary>Submit an entire changed frame.</summary>
    protected abstract void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws);

    /// <summary>Release backend resources.</summary>
    protected abstract void Release();

    /// <summary>Retire this panel and detach all mesh references.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _active = false;
        _draws.Clear();
        Release();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Stack-only draw scope. A default scope skips all commands.</summary>
public readonly ref struct RenderFrame
{
    private readonly RenderTarget? _target;
    private readonly long _sequence;
    internal RenderFrame(RenderTarget target, long sequence)
    {
        _target = target;
        _sequence = sequence;
    }

    /// <summary>Start one instance using existing geometry.</summary>
    public MeshBuilder Mesh(Mesh mesh) => new(this, mesh);

    /// <summary>Record one local or directional light for the whole panel.</summary>
    public void Light(scoped in Light light) => _target?.AddLight(_sequence, light);

    /// <summary>Record one preconfigured occurrence.</summary>
    public void Draw(scoped in MeshDraw draw) => _target?.Add(_sequence, draw);

    /// <summary>Borrow a contiguous collection without allocating an enumerator.</summary>
    public void Draw(scoped ReadOnlySpan<MeshDraw> draws)
    {
        if (_target is null) return;
        foreach (ref readonly var draw in draws) Draw(draw);
    }

    /// <summary>Record a reusable group. Each mesh remains owned by its device.</summary>
    public void Draw(Scene scene)
    {
        if (_target is null) return;
        foreach (ref readonly var light in CollectionsMarshal.AsSpan(scene.Lights)) Light(light);
        Draw(CollectionsMarshal.AsSpan(scene.Objects));
    }

    /// <summary>Submit at most once, even if a copy is disposed.</summary>
    public void Dispose() => _target?.End(_sequence);
}

/// <summary>One instance. The mesh buffers stay on the device.</summary>
public readonly ref struct MeshBuilder
{
    private readonly RenderFrame _frame;
    private readonly Mesh _mesh;
    private Material Surface { get; init; }
    private Matrix4x4 World { get; init; }

    internal MeshBuilder(RenderFrame frame, Mesh mesh)
    {
        _frame = frame;
        _mesh = mesh;
        Surface = new(Vector4.One);
        World = Matrix4x4.Identity;
    }

    /// <summary>Set the surface tint.</summary>
    public MeshBuilder Color(Vector4 color) => this with { Surface = new(color) };

    /// <summary>Use a physical surface on this occurrence only.</summary>
    public MeshBuilder Material(scoped in Material material) => this with { Surface = material };

    /// <summary>Set the local-to-world matrix.</summary>
    public MeshBuilder Transform(scoped in Matrix4x4 transform) => this with { World = transform };

    /// <summary>Record one draw without uploading any vertex or index data.</summary>
    public void Draw() => _frame.Draw(new MeshDraw(_mesh, World, Surface));
}
