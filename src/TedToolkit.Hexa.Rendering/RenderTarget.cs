using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>One persistent panel. Keeps the previous ordered command stream for exact comparisons.</summary>
public abstract partial class RenderTarget : IDisposable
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
    /// <summary>True when the submitted geometry stream differs from the previous successful pass.</summary>
    protected bool InstancesChanged { get; private set; } = true;
    private bool _active, _dirty = true, _disposed;

    /// <summary>Associate the panel with the device that owns its meshes.</summary>
    protected RenderTarget(object owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Retained managed command, lookup, change, light and transform array payloads.</summary>
    public long CommandStorageBytes =>
        (long)_draws.Capacity * Unsafe.SizeOf<MeshDraw>() +
        ((long)_locations.Length + _changes.Capacity) * sizeof(int) +
        (long)_lights.Length * Unsafe.SizeOf<Light>() +
        (long)_stack.Capacity * Unsafe.SizeOf<(Matrix4x4, long)>();

    /// <summary>Successful render passes, excluding texture reuse.</summary>
    public long PassCount { get; private set; }

    /// <summary>Begin one set of declarations. Closing the scope renders changes immediately.</summary>
    public RenderFrame Begin(int width, int height, scoped in Matrix4x4 camera, Vector4 background, Lighting? lighting = null,
        PanelPointer? pointer = null, bool culling = true)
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
        _pointer = pointer;
        _outline = default;
        _stack.Clear();
        var lights = lighting ?? Lighting.Studio;
        lights.EnvironmentMap?.Validate(_owner);
        if (lights != Lights)
        {
            if (!(lights.EnvironmentIntensity >= 0 && lights.Exposure >= 0) ||
                !float.IsFinite(lights.EnvironmentIntensity + lights.Exposure))
                throw new ArgumentOutOfRangeException(nameof(lighting));
            Lights = lights;
            _dirty = true;
        }
        _dirty |= _camera != camera || _background != background;
        _camera = camera;
        _background = background;
        BatchUpdate = UpdateKind.Full;
        _submitted = false;
        _culling = culling;
        _visits = _leaves = VisibleParts = CulledParts = 0;
        CommandsVisited = 0;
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

    internal void Add(long sequence, in MeshDraw input)
    {
        if (!_active || sequence != _sequence) throw new InvalidOperationException("Expired frame.");
        Validate(input);
        if (_stack.Count == 0) Record(_count++, input);
        else Record(_count++, input with { Transform = input.Transform * _stack[^1].World });
    }

    private void Validate(in MeshDraw draw)
    {
        var mesh = draw.Mesh;
        ArgumentNullException.ThrowIfNull(mesh);
        if (draw.Material.Maps is { } maps) ValidateMaps(mesh, maps);
        if (mesh.IsDisposed) throw new ObjectDisposedException(nameof(Mesh));
        if (!ReferenceEquals(mesh.Owner, _owner)) throw new ArgumentException("Mesh belongs to another device.");
    }

    private void ValidateMaps(Mesh mesh, MaterialMaps maps)
    {
        maps.Validate(_owner);
        if (!mesh.HasUV) throw new ArgumentException("A textured material requires vertex UVs.");
    }

    internal void End(long sequence)
    {
        if (!_active || sequence != _sequence) return;
        _active = false;
        if (_count < _draws.Count)
        {
            _draws.RemoveRange(_count, _draws.Count - _count);
            InstancesChanged = _dirty = true;
        }
        _dirty |= _lastLights != _lightCount;
        _lastLights = _lightCount;
        if (!_submitted)
        {
            _scene = null;
            _selected = default;
        }
        var draws = CollectionsMarshal.AsSpan(_draws);
        long epoch = ResourceEpoch.Current;
        if (_epoch != epoch)
        {
            Lights.EnvironmentMap?.Validate(_owner);
            foreach (ref readonly var draw in draws) Validate(draw);
            _epoch = epoch;
        }
        var overlay = ResolveOutline(draws);
        if (!_dirty && overlay == _previous) return;
        if (_dirty)
        {
            Render(_camera, _background, draws);
            _changes.Clear();
            InstancesChanged = false;
            PassCount++;
        }
        Composite(overlay.First, overlay.Last, overlay.Color, overlay.Width);
        _previous = overlay;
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
        _scene = null;
        _selected = default;
        _outline = default;
        _locations = [];
        Lights = default;
        Release();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Stack-only draw scope. A default scope skips all commands.</summary>
public readonly ref partial struct RenderFrame
{
    private readonly RenderTarget? _target;
    private readonly long _sequence;
    internal RenderFrame(RenderTarget target, long sequence)
    {
        _target = target;
        _sequence = sequence;
    }

    /// <summary>Start one instance using existing geometry.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MeshBuilder Mesh(Mesh mesh) => new(this, mesh);

    /// <summary>Record one local or directional light for the whole panel.</summary>
    public void Light(scoped in Light light) => _target?.AddLight(_sequence, light);

    /// <summary>Record one preconfigured occurrence.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Draw(scoped in MeshDraw draw) => _target?.Add(_sequence, draw);

    /// <summary>Borrow a contiguous collection without allocating an enumerator.</summary>
    public void Draw(scoped ReadOnlySpan<MeshDraw> draws)
    {
        if (_target is null) return;
        foreach (ref readonly var draw in draws) Draw(draw);
    }

    /// <summary>Record a reusable group. Each mesh remains owned by its device.</summary>
    public void Draw(Scene scene) => _target?.Submit(_sequence, scene);

    /// <summary>Submit at most once, even if a copy is disposed.</summary>
    public void Dispose() => _target?.End(_sequence);
}

/// <summary>One instance. The mesh buffers stay on the device.</summary>
public readonly ref struct MeshBuilder
{
    private static readonly Material White = new(Vector4.One);
    private readonly RenderFrame _frame;
    private readonly Mesh _mesh;
    private readonly Material _surface;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MeshBuilder(RenderFrame frame, Mesh mesh) : this(frame, mesh, White) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private MeshBuilder(RenderFrame frame, Mesh mesh, scoped in Material material)
    {
        _frame = frame;
        _mesh = mesh;
        _surface = material;
    }

    /// <summary>Set a simple tint.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MeshBuilder Color(Vector4 color) => Material(new Material(color));

    /// <summary>Choose the material for this occurrence.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MeshBuilder Material(scoped in Material material) => new(_frame, _mesh, material);

    /// <summary>Capture a matrix for further configuration.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TransformedMeshBuilder Transform(scoped in Matrix4x4 transform) => new(_frame, _mesh, transform, _surface);

    /// <summary>Capture the local pose.</summary>
    public TransformedMeshBuilder Transform(scoped in Transform transform) => Transform(transform.Matrix);

    /// <summary>Use the current transform scope.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Draw() => Draw(Matrix4x4.Identity);

    /// <summary>Borrow a matrix at the point of submission.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Draw(scoped in Matrix4x4 transform) => _frame.Draw(new MeshDraw(_mesh, transform, _surface));

    /// <summary>Submit a local pose.</summary>
    public void Draw(scoped in Transform transform) => Draw(transform.Matrix);
}

/// <summary>One immutable matrix snapshot, carried only after an explicit Transform call.</summary>
public readonly ref struct TransformedMeshBuilder
{
    private readonly RenderFrame _frame;
    private readonly Mesh _mesh;
    private readonly Matrix4x4 _world;
    private readonly Material _material;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TransformedMeshBuilder(RenderFrame frame, Mesh mesh, scoped in Matrix4x4 world, scoped in Material material)
    {
        _frame = frame;
        _mesh = mesh;
        _world = world;
        _material = material;
    }

    /// <summary>Choose a material without altering the source builder.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TransformedMeshBuilder Material(scoped in Material material) => new(_frame, _mesh, _world, material);
    /// <summary>Choose a tint.</summary>
    public TransformedMeshBuilder Color(Vector4 color) => Material(new Material(color));
    /// <summary>Replace the matrix.</summary>
    public TransformedMeshBuilder Transform(scoped in Matrix4x4 transform) => new(_frame, _mesh, transform, _material);
    /// <summary>Replace the pose.</summary>
    public TransformedMeshBuilder Transform(scoped in Transform transform) => Transform(transform.Matrix);
    /// <summary>Submit the configured occurrence.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Draw() => _frame.Draw(new MeshDraw(_mesh, _world, _material));
}
