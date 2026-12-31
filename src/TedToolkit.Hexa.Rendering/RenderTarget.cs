using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>One persistent panel. Keeps the previous ordered command stream for exact comparisons.</summary>
public abstract class RenderTarget : IDisposable
{
    private readonly object _owner;
    private readonly List<MeshDraw> _draws = new();
    private Matrix4x4 _camera;
    private Vector4 _background;
    private int _width, _height, _count;
    private long _sequence;
    private bool _active, _dirty = true, _disposed;

    /// <summary>Associate the panel with the device that owns its meshes.</summary>
    protected RenderTarget(object owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Successful render passes, excluding texture reuse.</summary>
    public long PassCount { get; private set; }

    /// <summary>Begin one set of declarations. Closing the scope renders changes immediately.</summary>
    public RenderFrame Begin(int width, int height, scoped in Matrix4x4 camera, Vector4 background)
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
        _dirty |= _camera != camera || _background != background;
        _camera = camera;
        _background = background;
        _count = 0;
        _active = true;
        return new(this, ++_sequence);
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
            if (!ReferenceEquals(old.Mesh, draw.Mesh) || old.Color != draw.Color || old.Transform != draw.Transform)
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

    internal void Add(in MeshDraw draw) => _target?.Add(_sequence, draw);

    /// <summary>Submit at most once, even if a copy is disposed.</summary>
    public void Dispose() => _target?.End(_sequence);
}

/// <summary>One instance. The mesh buffers stay on the device.</summary>
public readonly ref struct MeshBuilder
{
    private readonly RenderFrame _frame;
    private readonly Mesh _mesh;
    private Vector4 Tint { get; init; }
    private Matrix4x4 World { get; init; }

    internal MeshBuilder(RenderFrame frame, Mesh mesh)
    {
        _frame = frame;
        _mesh = mesh;
        Tint = Vector4.One;
        World = Matrix4x4.Identity;
    }

    /// <summary>Set the surface tint.</summary>
    public MeshBuilder Color(Vector4 color) => this with { Tint = color };

    /// <summary>Set the local-to-world matrix.</summary>
    public MeshBuilder Transform(scoped in Matrix4x4 transform) => this with { World = transform };

    /// <summary>Record one draw without uploading any vertex or index data.</summary>
    public void Draw() => _frame.Add(new MeshDraw(_mesh, World, Tint));
}
