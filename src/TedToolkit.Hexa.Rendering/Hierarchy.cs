using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

public sealed partial class Scene
{
    internal struct Slot
    {
        public uint Generation;
        public int Parent, First, Last, Previous, Next, Pending;
        public PickMode Picking;
        public Transform Local;
        public Matrix4x4 World;
        public Material Surface;
        public Mesh? Mesh;
        public bool Visible, Shown, Dirty, Queued, Edited;
    }

    // Index zero is the implicit root. Free slots reuse Next.
    private Slot[] _slots = [new Slot { World = Matrix4x4.Identity, Shown = true }];
    private int _free, _end = 1;
    private uint _generation;
    private bool _structureDirty;
    private readonly List<int> _pending = new();
    private int[] _journal = new int[16];
    private long _earliest;

    internal long Version { get; private set; }
    internal long Membership { get; private set; }
    internal int Capacity => _slots.Length;
    internal int First => _slots[0].First;
    internal bool CanReplay(long version) => version >= _earliest;
    internal int Change(long version) => _journal[(int)(version & (_journal.Length - 1))];

    /// <summary>World matrices resolved since creation, including invisible descendants.</summary>
    public long WorldUpdates { get; private set; }

    private void Publish(int index)
    {
        _journal[(int)(Version & (_journal.Length - 1))] = index;
        _earliest = Math.Max(_earliest, ++Version - _journal.Length);
    }

    private void Queue(int index, bool pose)
    {
        ref var node = ref _slots[index];
        node.Dirty |= pose;
        if (node.Edited) return;
        node.Edited = true;
        _pending.Add(index);
    }

    /// <summary>Add an occurrence with independent pose and material.</summary>
    public SceneNode Add(Mesh mesh) => Create(0, mesh ?? throw new ArgumentNullException(nameof(mesh)));
    /// <summary>Create a transform-only root.</summary>
    public SceneNode Group() => Create(0, null);

    internal ref Slot Data(int index) => ref _slots[index];
    internal ref readonly Slot Resolved(int index) { Resolve(); return ref _slots[index]; }
    internal bool Alive(SceneNode node) => node.Owner == this && _slots[node.Index].Generation == node.Generation;
    internal SceneNode? Handle(int index) => index == 0 ? null : new SceneNode(this, index, _slots[index].Generation);

    internal SceneNode Create(int parent, Mesh? mesh)
    {
        if (mesh?.IsDisposed == true) throw new ObjectDisposedException(nameof(mesh));
        if (_generation == uint.MaxValue) throw new InvalidOperationException("Scene node generations exhausted.");
        var index = _free;
        if (index != 0) _free = _slots[index].Next;
        else
        {
            if (_end == _slots.Length)
            {
                Array.Resize(ref _slots, checked(_end * 2));
                if (_journal.Length < _slots.Length * 2)
                {
                    _journal = new int[checked(_slots.Length * 2)];
                    _earliest = Version;
                }
            }
            index = _end++;
        }
        _slots[index] = new Slot
        {
            Generation = ++_generation, Mesh = mesh, Visible = true, Local = Transform.Identity,
            Surface = Material.Simple(Vector4.One),
        };
        Link(parent, index);
        _structureDirty = true;
        return new SceneNode(this, index, _generation);
    }

    private void Link(int parent, int index)
    {
        ref var p = ref _slots[parent];
        ref var child = ref _slots[index];
        child.Parent = parent;
        child.Previous = p.Last;
        child.Next = 0;
        if (p.Last != 0) _slots[p.Last].Next = index;
        else p.First = index;
        p.Last = index;
        Membership++;
        Queue(index, true);
    }

    private void Detach(int index)
    {
        ref var child = ref _slots[index];
        ref var p = ref _slots[child.Parent];
        if (child.Previous != 0) _slots[child.Previous].Next = child.Next;
        else p.First = child.Next;
        if (child.Next != 0) _slots[child.Next].Previous = child.Previous;
        else p.Last = child.Previous;
    }

    internal void Move(int index, SceneNode? parent, bool keepWorld)
    {
        if (parent is { } node && !Alive(node)) throw new ArgumentException("Foreign or retired parent.");
        var to = parent?.Index ?? 0;
        if (to == _slots[index].Parent) return;
        for (var i = to; i != 0; i = _slots[i].Parent)
            if (i == index) throw new InvalidOperationException("Circular scene hierarchy.");
        if (keepWorld)
        {
            Resolve();
            if (!Matrix4x4.Invert(_slots[to].World, out var inverse))
                throw new InvalidOperationException("Parent has a singular world matrix.");
            _slots[index].Local = Transform.FromMatrix(_slots[index].World * inverse);
        }
        Detach(index);
        Link(to, index);
    }

    internal void Remove(int root)
    {
        Detach(root);
        var index = root;
        while (true)
        {
            ref var node = ref _slots[index];
            if (node.First != 0)
            {
                index = node.First;
                node.First = _slots[index].Next;
                continue;
            }
            var parent = node.Parent;
            Publish(index);
            node = new Slot { Next = _free };
            _free = index;
            if (index == root) break;
            index = parent;
        }
        Membership++;
        _structureDirty = true;
    }

    internal void Replace(int index, Mesh? mesh)
    {
        if (mesh?.IsDisposed == true) throw new ObjectDisposedException(nameof(mesh));
        ref var node = ref _slots[index];
        if (ReferenceEquals(node.Mesh, mesh)) return;
        if ((node.Mesh?.PickData is null) != (mesh?.PickData is null)) _structureDirty = true;
        if (node.Mesh is null || mesh is null) Membership++;
        node.Mesh = mesh;
        Queue(index, false);
        MarkBounds(index);
    }

    internal void SetMaterial(int index, in Material value)
    {
        ref var node = ref _slots[index];
        if (node.Surface == value) return;
        node.Surface = value;
        Queue(index, false);
    }

    internal void SetPose(int index, in Transform value)
    {
        ref var node = ref _slots[index];
        if (node.Local == value) return;
        var next = value.Validated();
        if (node.Local == next) return;
        node.Local = next;
        Queue(index, true);
    }

    internal void SetVisible(int index, bool visible)
    {
        ref var node = ref _slots[index];
        if (node.Visible == visible) return;
        node.Visible = visible;
        Membership++;
        Queue(index, true);
    }

    internal int Next(int i, bool descend = true, int root = 0)
    {
        if (descend && _slots[i].First != 0) return _slots[i].First;
        while (i != root && _slots[i].Next == 0) i = _slots[i].Parent;
        return i == root ? 0 : _slots[i].Next;
    }

    internal void Resolve()
    {
        if (_pending.Count == 0) return;
        foreach (int index in _pending)
        {
            ref var edited = ref _slots[index];
            if (!edited.Edited) continue;
            if (!edited.Dirty)
            {
                edited.Edited = false;
                Publish(index);
                continue;
            }

            // Edits can arrive child first. Resolve the highest dirty ancestor once.
            int root = index;
            for (int p = edited.Parent; p != 0; p = _slots[p].Parent)
                if (_slots[p].Dirty) root = p;
            for (int i = root; i != 0; i = Next(i, root: root))
            {
                ref var node = ref _slots[i];
                ref readonly var parent = ref _slots[node.Parent];
                node.World = node.Local.Matrix * parent.World;
                node.Shown = node.Visible && parent.Shown;
                node.Dirty = node.Edited = false;
                WorldUpdates++;
                MarkBounds(i);
                Publish(i);
            }
        }
        _pending.Clear();
    }
}
