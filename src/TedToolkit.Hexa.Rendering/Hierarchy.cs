using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

public sealed partial class Scene
{
    internal struct Slot
    {
        public long Generation;
        public int Parent, First, Last, Previous, Next, Pending;
        public PickMode Picking;
        public Transform Local;
        public Matrix4x4 World;
        public Material Surface;
        public Mesh? Mesh;
        public bool Visible, Shown, Dirty, Queued;
    }

    // Index zero is the implicit root. Free slots reuse Next.
    private Slot[] _slots = [new Slot { World = Matrix4x4.Identity, Shown = true }];
    private int _free, _end = 1;
    private long _generation;
    private bool _changed, _structureDirty;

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
        var index = _free;
        if (index != 0) _free = _slots[index].Next;
        else
        {
            if (_end == _slots.Length) Array.Resize(ref _slots, _end * 2);
            index = _end++;
        }
        _slots[index] = new Slot
        {
            Generation = checked(++_generation), Mesh = mesh, Visible = true, Local = Transform.Identity,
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
        _changed = child.Dirty = true;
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
            node = new Slot { Next = _free };
            _free = index;
            if (index == root) break;
            index = parent;
        }
        _structureDirty = _changed = true;
    }

    internal void Replace(int index, Mesh? mesh)
    {
        if (mesh?.IsDisposed == true) throw new ObjectDisposedException(nameof(mesh));
        ref var node = ref _slots[index];
        if (ReferenceEquals(node.Mesh, mesh)) return;
        if ((node.Mesh?.PickData is null) != (mesh?.PickData is null)) _structureDirty = true;
        node.Mesh = mesh;
        MarkBounds(index);
    }

    internal void SetPose(int index, in Transform value)
    {
        ref var node = ref _slots[index];
        if (node.Local == value) return;
        node.Local = value.Validated();
        _changed = node.Dirty = true;
    }

    internal void SetVisible(int index, bool visible)
    {
        ref var node = ref _slots[index];
        if (node.Visible == visible) return;
        node.Visible = visible;
        _changed = node.Dirty = true;
    }

    private int Next(int i, bool descend = true)
    {
        if (descend && _slots[i].First != 0) return _slots[i].First;
        while (i != 0 && _slots[i].Next == 0) i = _slots[i].Parent;
        return _slots[i].Next;
    }

    private void Resolve()
    {
        if (!_changed) return;
        for (int i = _slots[0].First; i != 0; i = Next(i))
        {
            ref var node = ref _slots[i];
            if (!node.Dirty) continue;
            ref readonly var parent = ref _slots[node.Parent];
            node.World = node.Local.Matrix * parent.World;
            node.Shown = node.Visible && parent.Shown;
            node.Dirty = false;
            MarkBounds(i);
            for (var j = node.First; j != 0; j = _slots[j].Next) _slots[j].Dirty = true;
        }
        _changed = false;
    }

    internal void Submit(scoped in RenderFrame frame)
    {
        Resolve();
        for (int i = _slots[0].First; i != 0; i = Next(i, _slots[i].Shown))
        {
            ref readonly var node = ref _slots[i];
            if (node.Shown && node.Mesh is { } mesh)
                frame.Draw(new MeshDraw(mesh, node.World, node.Surface)
                    { Node = new SceneNode(this, i, node.Generation) });
        }
    }
}
