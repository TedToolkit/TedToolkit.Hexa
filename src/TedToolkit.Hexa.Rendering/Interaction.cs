using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Normalized position from the top left, release gesture and physical pixels per logical unit.</summary>
public readonly record struct PanelPointer(Vector2 Position, bool Clicked, float PixelScale = 1);

public abstract partial class RenderTarget
{
    private readonly List<(Matrix4x4 World, long Token)> _stack = new();
    private long _stamp;
    private PanelPointer? _pointer;
    private (SceneNode Node, Vector4 Color, float Width) _outline;
    private (int First, int Last, Vector4 Color, float Width) _previous;

    private bool Current(long sequence) => _active && sequence == _sequence;

    internal bool Clicked(long sequence) => Current(sequence) && _pointer?.Clicked == true;

    internal PickHit? Pick(long sequence, Scene scene)
    {
        if (!Current(sequence) || _pointer is not { } pointer) return null;
        var uv = pointer.Position;
        if (uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1) return null;
        var projection = _stack.Count == 0 ? _camera : _stack[^1].World * _camera;
        if (!Matrix4x4.Invert(projection, out var inverse)) return null;
        var near = Project(0);
        var segment = Project(1) - near;
        var hit = scene.Pick(near, segment, segment.Length());
        if (_stack.Count == 0 || hit is not { } local) return hit;
        var world = _stack[^1].World;
        if (!Matrix4x4.Invert(world, out var invWorld)) return null;
        var point = Vector3.Transform(local.Position, world);
        var normal = Vector3.Normalize(Vector3.TransformNormal(local.Normal, Matrix4x4.Transpose(invWorld)));
        return local with
        {
            Position = point, Normal = world.GetDeterminant() < 0 ? -normal : normal,
            Distance = Vector3.Distance(Vector3.Transform(near, world), point),
        };

        Vector3 Project(float depth)
        {
            var p = Vector4.Transform(new Vector4(2 * uv.X - 1, 1 - 2 * uv.Y, depth, 1), inverse);
            return new Vector3(p.X, p.Y, p.Z) / p.W;
        }
    }

    internal TransformScope Push(long sequence, scoped in Matrix4x4 matrix)
    {
        if (!Current(sequence)) throw new InvalidOperationException("Expired frame.");
        var world = _stack.Count == 0 ? matrix : matrix * _stack[^1].World;
        _stack.Add((world, ++_stamp));
        return new TransformScope(this, _stamp);
    }

    internal void Pop(long token)
    {
        if (_stack.Count != 0 && token == _stack[^1].Token) _stack.RemoveAt(_stack.Count - 1);
    }

    internal void Outline(long sequence, SceneNode node, Vector4 color, float width)
    {
        if (!Current(sequence)) throw new InvalidOperationException("Expired frame.");
        if (!float.IsFinite(width) || width < 0) throw new ArgumentOutOfRangeException(nameof(width));
        _outline = (node, color, width * (_pointer?.PixelScale ?? 1));
    }

    private (int First, int Last, Vector4 Color, float Width) ResolveOutline(ReadOnlySpan<MeshDraw> draws)
    {
        if (_outline.Width <= 0 || !_outline.Node.IsAlive) return default;
        if (_submitted && _outline.Node.Owner == _scene)
        {
            var range = Selection(_outline.Node);
            return range.First == 0 ? default : (range.First, range.Last, _outline.Color, _outline.Width);
        }
        int first = 0, last = 0;
        for (var i = 0; i < draws.Length; i++)
        {
            var node = draws[i].Node;
            while (node.IsAlive && node != _outline.Node) node = node.Parent ?? default;
            if (node != _outline.Node)
            {
                if (first != 0) break;
                continue;
            }
            if (first == 0) first = i + 1;
            last = i + 1;
        }
        return first == 0 ? default : (first, last, _outline.Color, _outline.Width);
    }

    /// <summary>Composite the visible token range of a selected subtree. Zero clears selection.</summary>
    protected virtual void Composite(int first, int last, Vector4 color, float width) { }
}

public readonly ref partial struct RenderFrame
{
    /// <summary>True on an in-panel release without dragging.</summary>
    public bool Clicked() => _target?.Clicked(_sequence) == true;

    /// <summary>Hit-test the current pointer against the supplied scene, including during hover.</summary>
    public PickHit? Pick(Scene scene) => _target?.Pick(_sequence, scene);

    /// <summary>Compose nested object poses until disposal. Lights stay in world space.</summary>
    public TransformScope Transform(scoped in Matrix4x4 matrix) =>
        _target is null ? default : _target.Push(_sequence, matrix);

    /// <summary>Compose a local pose until disposal.</summary>
    public TransformScope Transform(scoped in Transform pose) => Transform(pose.Matrix);

    /// <summary>Highlight a node or its visible subtree in this panel.</summary>
    public OutlineBuilder Outline(SceneNode node) => new(_target, _sequence, node);
}

/// <summary>Pop one local pose. Copies retire only their own entry.</summary>
public readonly ref struct TransformScope
{
    private readonly RenderTarget? _target;
    private readonly long _stamp;
    internal TransformScope(RenderTarget target, long stamp) { _target = target; _stamp = stamp; }
    /// <summary>Restore the previous pose.</summary>
    public void Dispose() => _target?.Pop(_stamp);
}

/// <summary>Configure a single panel-local selection.</summary>
public readonly ref struct OutlineBuilder
{
    private readonly RenderTarget? _target;
    private readonly long _sequence;
    private readonly SceneNode _node;
    private Vector4 Tint { get; init; }
    private float Size { get; init; }
    internal OutlineBuilder(RenderTarget? target, long sequence, SceneNode node)
    {
        _target = target;
        _sequence = sequence;
        _node = node;
        Tint = new(1, 0.65f, 0.07f, 1);
        Size = 2;
    }

    /// <summary>Choose display RGBA.</summary>
    public OutlineBuilder Color(Vector4 color) => this with { Tint = color };
    /// <summary>Choose logical pixels.</summary>
    public OutlineBuilder Width(float pixels) => this with { Size = pixels };
    /// <summary>Apply on this frame. The last outline wins.</summary>
    public void Draw() => _target?.Outline(_sequence, _node, Tint, Size);
}
