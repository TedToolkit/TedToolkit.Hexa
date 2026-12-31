using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

public abstract partial class RenderTarget
{
    private readonly List<int> _changes = new();
    private Scene? _scene;
    private long _cursor = -1, _membership = -1, _epoch;
    private Matrix4x4 _pose;
    private int[] _locations = [];
    private int _sceneCount;
    private bool _submitted;
    private SceneNode _selected;
    private (int First, int Last) _interval;

    /// <summary>Command records examined on the last frame, excluding resource revalidation.</summary>
    public int CommandsVisited { get; private set; }

    /// <summary>Number of full scene snapshots taken by this panel.</summary>
    public long Snapshots { get; private set; }

    /// <summary>Changed dense command indices. Ignore entries past the current length after removals.</summary>
    protected ReadOnlySpan<int> ChangedCommands => CollectionsMarshal.AsSpan(_changes);

    internal void Submit(long sequence, Scene scene)
    {
        if (!Current(sequence)) throw new InvalidOperationException("Expired frame.");
        ArgumentNullException.ThrowIfNull(scene);
        foreach (ref readonly var light in CollectionsMarshal.AsSpan(scene.Lights)) AddLight(sequence, light);
        scene.Resolve();
        var pose = _stack.Count == 0 ? Matrix4x4.Identity : _stack[^1].World;
        if (_count != 0 || _submitted)
        {
            Snapshot(scene, pose, false);
            return;
        }

        _submitted = true;
        bool replay = ReferenceEquals(scene, _scene) && pose == _pose && scene.CanReplay(_cursor);
        _scene = scene;
        _pose = pose;
        long previous = _cursor;
        _cursor = -1; // If validation fails, retry with a complete snapshot.
        if (_locations.Length < scene.Capacity) Array.Resize(ref _locations, scene.Capacity);
        if (!replay)
        {
            _selected = default;
            Array.Clear(_locations);
            Snapshot(scene, pose, true);
        }
        else
        {
            _count = _sceneCount;
            for (long change = previous; change < scene.Version; change++)
                Apply(scene, scene.Change(change));
        }
        if (_membership != scene.Membership) _selected = default;
        _membership = scene.Membership;
        _cursor = scene.Version;
        _sceneCount = _count;
    }

    private void Snapshot(Scene scene, in Matrix4x4 pose, bool cache)
    {
        Snapshots++;
        for (int i = scene.First; i != 0; i = scene.Next(i, scene.Data(i).Shown))
        {
            ref readonly var node = ref scene.Data(i);
            if (!node.Shown || node.Mesh is null) continue;
            var command = Command(scene, i, node, pose);
            Validate(command);
            Record(_count++, command);
            if (cache) _locations[i] = _count;
        }
    }

    private static MeshDraw Command(Scene scene, int index, in Scene.Slot node, in Matrix4x4 pose) =>
        new(node.Mesh!, pose.IsIdentity ? node.World : node.World * pose, node.Surface)
        { Node = new SceneNode(scene, index, node.Generation) };

    private void Apply(Scene scene, int slot)
    {
        ref readonly var node = ref scene.Data(slot);
        int position = _locations[slot] - 1;
        if (node.Shown && node.Mesh is not null)
        {
            var command = Command(scene, slot, node, _pose);
            Validate(command);
            if (position < 0)
            {
                position = _count++;
                _locations[slot] = _count;
            }
            Record(position, command);
        }
        else if (position >= 0)
        {
            _locations[slot] = 0;
            if (position == --_count) return;
            ref readonly var last = ref CollectionsMarshal.AsSpan(_draws)[_count];
            _locations[last.Node.Index] = position + 1;
            Record(position, last);
        }
    }

    private void Record(int position, in MeshDraw draw)
    {
        CommandsVisited++;
        if (position == _draws.Count) _draws.Add(draw);
        else
        {
            ref var old = ref CollectionsMarshal.AsSpan(_draws)[position];
            if (ReferenceEquals(old.Mesh, draw.Mesh) && old.Node == draw.Node &&
                old.Material == draw.Material && old.Transform == draw.Transform) return;
            old = draw;
        }
        Changed(position);
    }

    private void Changed(int position)
    {
        _changes.Add(position);
        InstancesChanged = _dirty = true;
    }

    // Swapping out a hidden draw can split a subtree. Repack only when a newly
    // selected group needs a contiguous token range after a membership change.
    private (int First, int Last) Selection(SceneNode selected)
    {
        if (selected == _selected) return _interval;
        if (selected.Index >= _locations.Length) return default;
        _selected = selected;
        if (_scene!.Data(selected.Index).First == 0)
        {
            int token = _locations[selected.Index];
            return _interval = (token, token);
        }
        int first = int.MaxValue, last = 0, count = 0;
        int root = selected.Index;
        for (int i = root; i != 0; i = _scene.Next(i, root: root))
        {
            int token = i < _locations.Length ? _locations[i] : 0;
            if (token == 0) continue;
            first = Math.Min(first, token);
            last = Math.Max(last, token);
            count++;
        }
        if (count == 0) return _interval = default;
        if (last - first + 1 != count)
        {
            var draws = CollectionsMarshal.AsSpan(_draws);
            int dest = first - 1;
            for (int i = root; i != 0; i = _scene.Next(i, root: root))
            {
                if (i >= _locations.Length || _locations[i] == 0) continue;
                int from = _locations[i] - 1;
                if (from != dest)
                {
                    (draws[from], draws[dest]) = (draws[dest], draws[from]);
                    _locations[draws[from].Node.Index] = from + 1;
                    _locations[i] = dest + 1;
                    Changed(from);
                    Changed(dest);
                }
                ++dest;
            }
        }
        return _interval = (first, first + count - 1);
    }
}
