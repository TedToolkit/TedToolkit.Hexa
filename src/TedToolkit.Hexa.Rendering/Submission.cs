using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

public abstract partial class RenderTarget
{
    private readonly List<int> _changes = new();
    private Scene? _scene;
    private long _cursor = -1, _membership = -1, _epoch;
    private Matrix4x4 _pose;
    private int[] _locations = [];

    // A contiguous snapshot maps slot to command by subtraction. The lookup
    // table stays valid for holes, visibility swaps and selection repacking.
    private int _sceneCount, _firstSlot;
    private bool _submitted, _centered;
    private SceneNode _selected;
    private (int First, int Last) _interval;

    /// <summary>Attributes changed in a single coalesced update with stable command indices.</summary>
    protected enum UpdateKind
    {
        /// <summary>Changes may include moves between batches or repeated indices.</summary>
        Full,
        /// <summary>Only the final two instance attributes changed.</summary>
        Material,
        /// <summary>Only world positions changed.</summary>
        Translation,
        /// <summary>Only world transforms changed.</summary>
        Transform,
    }

    /// <summary>Smallest safe update for the current command stream.</summary>
    protected UpdateKind BatchUpdate { get; private set; }

    /// <summary>One coalesced material batch with no command moves or transform changes.</summary>
    protected bool MaterialBatchOnly => BatchUpdate == UpdateKind.Material;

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
            var frustum = _culling ? new Frustum(pose * _camera) : default;
            int start = _count;
            Snapshot(scene, pose, frustum, false);
            VisibleParts += _count - start;
            CulledParts += scene.ShownCount - (_count - start);
            return;
        }

        _submitted = true;
        bool replay = ReferenceEquals(scene, _scene) && pose == _pose && scene.CanReplay(_cursor)
            && _lastCulling == _culling;
        bool moving = _culling && (!replay || _lastCamera != _camera);
        var current = moving ? new Frustum(pose * _camera) : _frustum;
        _scene = scene;
        _pose = pose;
        long previous = _cursor;
        _cursor = -1; // If validation fails, retry with a complete snapshot.
        if (_locations.Length < scene.Capacity) Array.Resize(ref _locations, scene.Capacity);
        if (!replay)
        {
            _selected = default;
            Array.Clear(_locations);
            if (_culling) scene.SpatialIndex();
            _firstSlot = 0;
            _centered = true;
            Snapshot(scene, pose, current, true);
        }
        else if (!moving && scene.PoseBatchSize > 0 && scene.Version - previous == scene.PoseBatchSize)
        {
            _count = _sceneCount;
            ReplayPoses(scene, current);
        }
        else if (!moving && previous >= scene.GeometryVersion)
        {
            _count = _sceneCount;
            if (previous != scene.Version) ReplayMaterials(scene, previous);
        }
        else
        {
            _count = _sceneCount;
            for (long change = previous; change < scene.Version; change++)
            {
                int slot = scene.Change(change);
                Apply(scene, slot, scene.Content(slot).Shown && scene.Content(slot).Mesh is not null && InView(scene, slot, current));
            }
            if (moving) MoveCamera(scene, current);
        }
        if (_membership != scene.Membership) _selected = default;
        _membership = scene.Membership;
        _cursor = scene.Version;
        _sceneCount = VisibleParts = _count;
        CulledParts = scene.ShownCount - _count;
        _frustum = current;
        _lastCamera = _camera;
        _lastCulling = _culling;
    }

    private void ReplayPoses(Scene scene, in Frustum frustum)
    {
        int initial = _changes.Count;
        bool translate = scene.TranslationOnly && _pose.IsIdentity;
        if (initial == 0) BatchUpdate = translate ? UpdateKind.Translation : UpdateKind.Transform;
        var first = scene.PoseChanges(out var wrapped);
        ReplayRun(scene, first, frustum, translate);
        if (!wrapped.IsEmpty) ReplayRun(scene, wrapped, frustum, translate);
        if (_changes.Count != initial) InstancesChanged = _dirty = true;
    }

    private void ReplayRun(Scene scene, ReadOnlySpan<int> slots, in Frustum frustum, bool translate)
    {
        var draws = CollectionsMarshal.AsSpan(_draws);
        bool identity = _pose.IsIdentity;
        int first = _firstSlot;
        int i = 0;
        if (first != 0 && identity && (!_culling || _centered))
        {
            // Until a visibility transition the retained commands are consecutive.
            // Resume at the first uncertain slot without replaying earlier edits.
            var commands = draws[.._count];
            if (translate)
            {
                // Gather independent positions before testing the four centers.
                // No command is written until the entire group is known to be
                // retained. The scalar loop handles a failed group and the tail.
                const int groupSize = 4;
                for (; i <= slots.Length - groupSize; i += groupSize)
                {
                    int a = slots[i], b = slots[i + 1], c = slots[i + 2], d = slots[i + 3];
                    if ((uint)(a - first) >= (uint)commands.Length || (uint)(b - first) >= (uint)commands.Length ||
                        (uint)(c - first) >= (uint)commands.Length || (uint)(d - first) >= (uint)commands.Length) break;
                    var pa = scene.Data(a).WorldPosition;
                    var pb = scene.Data(b).WorldPosition;
                    var pc = scene.Data(c).WorldPosition;
                    var pd = scene.Data(d).WorldPosition;
                    if (_culling && !(frustum.Contains(pa) & frustum.Contains(pb) &
                                      frustum.Contains(pc) & frustum.Contains(pd))) break;
                    if (commands[a - first].Move(pa)) _changes.Add(a - first);
                    if (commands[b - first].Move(pb)) _changes.Add(b - first);
                    if (commands[c - first].Move(pc)) _changes.Add(c - first);
                    if (commands[d - first].Move(pd)) _changes.Add(d - first);
                }
            }
            for (; i < slots.Length; ++i)
            {
                int slot = slots[i];
                int position = slot - first;
                if ((uint)position >= (uint)commands.Length) break;
                ref readonly var node = ref scene.Data(slot);
                if (_culling && !frustum.Contains(node.WorldPosition)) break;
                ref var draw = ref commands[position];
                if (translate ? draw.Move(node.WorldPosition) : draw.SetTransform(scene.World(slot)))
                    _changes.Add(position);
            }
            CommandsVisited += i;
            if (_culling)
            {
                _visits += i;
                _leaves += i;
            }
        }
        if (i < slots.Length) ReplayRemaining(scene, slots[i..], frustum, translate);
    }

    private void ReplayRemaining(Scene scene, ReadOnlySpan<int> slots, in Frustum frustum, bool translate)
    {
        var draws = CollectionsMarshal.AsSpan(_draws);
        bool identity = _pose.IsIdentity;
        foreach (int slot in slots)
        {
            int position = _firstSlot == 0 ? _locations[slot] - 1 : slot - _firstSlot;
            if ((uint)position >= (uint)_count) position = -1;
            ref readonly var node = ref scene.Data(slot);
            if (_culling)
            {
                bool visible = scene.Content(slot).Shown && scene.Content(slot).Mesh is not null && InView(scene, slot, frustum, position >= 0);
                if (visible != (position >= 0))
                {
                    BatchUpdate = UpdateKind.Full;
                    Apply(scene, slot, visible);
                    // Adding a newly visible part can grow the command buffer.
                    draws = CollectionsMarshal.AsSpan(_draws);
                    continue;
                }
            }
            if (position < 0) continue;
            CommandsVisited++;
            ref var draw = ref draws[position];
            if (translate)
            {
                if (!draw.Move(node.WorldPosition)) continue;
            }
            else
            {
                var world = scene.World(slot);
                if (!identity) world *= _pose;
                if (!draw.SetTransform(world)) continue;
            }
            _changes.Add(position);
        }
    }

    // The panel has already seen the latest geometry and camera. Its visible
    // slots, world matrices and mesh references are still valid.
    private void ReplayMaterials(Scene scene, long previous)
    {
        var draws = CollectionsMarshal.AsSpan(_draws);
        bool single = scene.Version - previous == scene.MaterialBatchSize;
        if (single && _changes.Count == 0) BatchUpdate = UpdateKind.Material;
        // For one large batch the visible span can be cheaper than chasing
        // scattered locations. Some edits may be culled, so compare each value.
        // Lagging panels replay the journal, including repeated slot edits.
        if (single && scene.MaterialBatchSize >= _count)
        {
            CommandsVisited += _count;
            for (int position = 0; position < _count; ++position)
            {
                ref var draw = ref draws[position];
                ApplyMaterial(position, ref draw, scene.Surface(draw.Node.Index));
            }
            return;
        }
        for (long change = previous; change < scene.Version; ++change)
        {
            int slot = scene.Change(change);
            int position = _locations[slot] - 1;
            if (position < 0) continue;
            CommandsVisited++;
            ApplyMaterial(position, ref draws[position], scene.Surface(slot));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyMaterial(int position, ref MeshDraw draw, in Material value)
    {
        if (draw.HasMaterial(value)) return;
        if (value.Maps is { } maps) ValidateMaps(draw.Mesh, maps);
        draw.SetMaterial(value);
        _changes.Add(position);
        InstancesChanged = _dirty = true;
    }

    private void Snapshot(Scene scene, in Matrix4x4 pose, in Frustum frustum, bool cache)
    {
        Snapshots++;
        for (int i = scene.First; i != 0; i = scene.Next(i, scene.Content(i).Shown))
        {
            if (!scene.Content(i).Shown || scene.Content(i).Mesh is null) continue;
            var command = Command(scene, i, pose);
            Validate(command);
            if (!InView(scene, i, frustum)) continue;
            Record(_count++, command);
            if (!cache) continue;
            _centered &= command.Mesh.HasBounds && command.Mesh.Center == Vector3.Zero;
            _locations[i] = _count;
            if (_count == 1) _firstSlot = i;
            else if (i - _firstSlot != _count - 1) _firstSlot = 0;
        }
    }

    private static MeshDraw Command(Scene scene, int index, in Matrix4x4 pose) =>
        new(scene.Content(index).Mesh!, pose.IsIdentity ? scene.World(index) : scene.World(index) * pose, scene.Surface(index))
        { Node = scene.NodeAt(index) };

    private void Apply(Scene scene, int slot, bool visible)
    {
        int position = _locations[slot] - 1;
        if (visible)
        {
            var command = Command(scene, slot, _pose);
            _centered &= command.Mesh.HasBounds && command.Mesh.Center == Vector3.Zero;
            Validate(command);
            if (position < 0)
            {
                _selected = default;
                _firstSlot = 0;
                position = _count++;
                _locations[slot] = _count;
            }
            Record(position, command);
        }
        else if (position >= 0)
        {
            _selected = default;
            _firstSlot = 0;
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
        BatchUpdate = UpdateKind.Full;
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
        // The only root covers every submitted part, even after a camera swap.
        int root = selected.Index;
        if (_scene.First == root && _scene.Content(root).Next == 0)
            return _interval = _sceneCount == 0 ? default : (1, _sceneCount);

        // Only examine visible commands. A selected subassembly may have millions
        // of hidden descendants. Keep its visible tokens contiguous in one pass.
        var draws = CollectionsMarshal.AsSpan(_draws);
        int first = -1, end = -1;
        for (int i = 0; i < _sceneCount; ++i)
        {
            int slot = draws[i].Node.Index;
            while (slot != 0 && slot != root) slot = _scene.Data(slot).Parent;
            if (slot == 0) continue;
            if (first < 0) first = end = i;
            if (i != end)
            {
                _firstSlot = 0;
                (draws[i], draws[end]) = (draws[end], draws[i]);
                _locations[draws[i].Node.Index] = i + 1;
                _locations[draws[end].Node.Index] = end + 1;
                Changed(i);
                Changed(end);
            }
            ++end;
        }
        return _interval = first < 0 ? default : (first + 1, end);
    }
}
