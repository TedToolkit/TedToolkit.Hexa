using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

public sealed partial class Scene
{
    // Higher priorities subsume earlier edits to the same slot.
    internal enum Edit : byte { None, Material, Mesh, Pose }

    // Validate handles and coalesce material edits without touching the hierarchy.
    private struct NodeState
    {
        // Low 28 bits hold the palette key, then two traversal flags
        // and the two-bit edit priority. Generation keeps all 32 bits.
        private const int KeyBits = 28, EditShift = KeyBits + 2;
        private const int CountedFlag = 1 << KeyBits, QueuedFlag = CountedFlag << 1;
        internal uint Generation;
        internal const int MaxKey = CountedFlag - 1;
        private int _flags;

        internal int Key
        {
            readonly get => _flags & MaxKey;
            set => _flags = (_flags & ~MaxKey) | value;
        }

        internal Edit PendingEdit
        {
            readonly get => (Edit)((uint)_flags >> EditShift);
            set => _flags = (_flags & ~(3 << EditShift)) | ((int)value << EditShift);
        }

        internal bool Counted
        {
            readonly get => (_flags & CountedFlag) != 0;
            set => _flags = value ? _flags | CountedFlag : _flags & ~CountedFlag;
        }

        internal bool Queued
        {
            readonly get => (_flags & QueuedFlag) != 0;
            set => _flags = value ? _flags | QueuedFlag : _flags & ~QueuedFlag;
        }
    }

    internal struct Slot
    {
        // Two 16-byte groups. Position writes need First to detect leaves,
        // while world composition needs Parent. A link is a nonnegative
        // array index so its sign bit can hold the corresponding basis flag.
        public Vector3 Position;
        private int _first;
        public Vector3 WorldPosition;
        private int _parent;

        public int Parent
        {
            readonly get => _parent & int.MaxValue;
            set => _parent = (_parent & int.MinValue) | value;
        }
        public int First
        {
            readonly get => _first & int.MaxValue;
            set => _first = (_first & int.MinValue) | value;
        }
        public bool LocalBasis
        {
            readonly get => _first < 0;
            set => _first = First | (value ? int.MinValue : 0);
        }
        public bool WorldBasis
        {
            readonly get => _parent < 0;
            set => _parent = Parent | (value ? int.MinValue : 0);
        }
    }

    internal struct Part
    {
        public Mesh? Mesh;
        public int Last, Previous, Next, Pending;
        public bool Visible, Shown;
        public PickMode Picking;
    }

    private Part[] _parts;
    internal ref Part Content(int index) => ref _parts[index];

    // Index zero is the implicit root. Free slots reuse Next.
    private Slot[] _slots;
    private NodeState[] _states;
    private int _free, _end = 1;
    private uint _generation;
    private bool _structureDirty;
    // Material-only batches have no geometry. Leaf-only batches have no
    // other edits. A mixture sets both flags and uses the hierarchy walk.
    private bool _pendingGeometry, _hasOtherEdits;
    private readonly List<int> _pending;
    private int[] _journal;
    private ulong[] _poseBits = [];
    private int _journalWrite;
    private long _earliest;

    /// <summary>Create an empty scene that grows as parts are added.</summary>
    public Scene() : this(0) { }

    /// <summary>Reserve slots for the expected number of groups and parts.</summary>
    public Scene(int capacity)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _slots = new Slot[checked(capacity + 1)];
        _parts = new Part[_slots.Length];
        _states = new NodeState[_slots.Length];
        _pages = new Basis[PageCount(_slots.Length)][];
        _parts[0].Shown = true;
        _journal = new int[Math.Max(16, checked(_slots.Length * 2))];
        _pending = new List<int>(capacity);
    }

    /// <summary>Array payload for nodes, poses, materials, pending edits and the panel replay journal.</summary>
    public long StorageBytes => PoseBytes + (long)_poseBits.Length * sizeof(ulong) + (_materials?.Bytes ?? 0) +
        (long)_slots.Length * (Unsafe.SizeOf<Slot>() + Unsafe.SizeOf<Part>()) +
        (long)_states.Length * Unsafe.SizeOf<NodeState>() +
        ((long)_pending.Capacity + _journal.Length) * sizeof(int);

    /// <summary>Shared spatial index array payload, excluding mesh-local triangle data.</summary>
    public long SpatialIndexBytes => (_index?.Bytes ?? 0) + (long)_boxOrder.Length * sizeof(int);

    internal int ShownCount { get; private set; }
    internal long Version { get; private set; }
    internal long GeometryVersion { get; private set; }
    internal long Membership { get; private set; }
    internal int Capacity => _slots.Length;
    internal int First => _slots[0].First;
    internal bool CanReplay(long version) => version >= _earliest;
    // A single batch occupies at most two contiguous slices of the ring.
    internal ReadOnlySpan<int> PoseChanges(out ReadOnlySpan<int> wrapped)
    {
        int first = _journalWrite - PoseBatchSize;
        if (first >= 0)
        {
            wrapped = default;
            return _journal.AsSpan(first, PoseBatchSize);
        }
        wrapped = _journal.AsSpan(0, _journalWrite);
        return _journal.AsSpan(_journal.Length + first);
    }

    internal int Change(long version)
    {
        // CanReplay guarantees that the requested entry is at most one lap behind.
        int position = _journalWrite - (int)(Version - version);
        return _journal[position < 0 ? position + _journal.Length : position];
    }

    /// <summary>World matrices resolved since creation, including invisible descendants.</summary>
    public long WorldUpdates { get; private set; }

    private void Publish(int index)
    {
        ref var slot = ref _parts[index];
        bool counted = slot.Shown && slot.Mesh is not null;
        bool wasCounted = _states[index].Counted;
        if (counted != wasCounted)
        {
            _states[index].Counted = counted;
            ShownCount += counted ? 1 : -1;
        }
        Log(index);
        GeometryVersion = Version;
    }

    private void Log(int index)
    {
        MaterialBatchSize = PoseBatchSize = 0;
        _journal[_journalWrite] = index;
        if (++_journalWrite == _journal.Length) _journalWrite = 0;
        _earliest = Math.Max(_earliest, ++Version - _journal.Length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Queue(int index, Edit edit)
    {
        // Even a lower-priority edit can disqualify a pose-only batch.
        _hasOtherEdits = true;
        ref var state = ref _states[index];
        if (state.PendingEdit >= edit) return;
        if (state.PendingEdit == Edit.None) _pending.Add(index);
        state.PendingEdit = edit;
        if (edit != Edit.Material) _pendingGeometry = true;
    }

    /// <summary>Add an occurrence with independent pose and material.</summary>
    public SceneNode Add(Mesh mesh) => Create(0, mesh ?? throw new ArgumentNullException(nameof(mesh)));
    /// <summary>Create a transform-only root.</summary>
    public SceneNode Group() => Create(0, null);

    internal ref Slot Data(int index) => ref _slots[index];
    internal ref readonly Part Resolved(int index) { Resolve(); return ref _parts[index]; }
    internal bool Alive(SceneNode node) => node.Owner == this && _states[node.Index].Generation == node.Generation;
    internal SceneNode NodeAt(int index) => new(this, index, _states[index].Generation);
    internal SceneNode? Handle(int index) => index == 0 ? null : NodeAt(index);

    internal SceneNode Create(int parent, Mesh? mesh)
    {
        if (mesh?.IsDisposed == true) throw new ObjectDisposedException(nameof(mesh));
        if (_generation == uint.MaxValue) throw new InvalidOperationException("Scene node generations exhausted.");
        var index = _free;
        if (index != 0) _free = _parts[index].Next;
        else
        {
            if (_end == _slots.Length)
            {
                Array.Resize(ref _slots, checked(_end * 2));
                Array.Resize(ref _parts, _slots.Length);
                Array.Resize(ref _states, _slots.Length);
                GrowBases();
                _materials?.Resize(_states);
                if (_journal.Length < _slots.Length * 2)
                {
                    _journal = new int[checked(_slots.Length * 2)];
                    _journalWrite = 0;
                    _earliest = Version;
                }
            }
            index = _end++;
        }
        _states[index].Generation = ++_generation;
        _parts[index] = new Part { Mesh = mesh, Visible = true };
        _slots[index] = default;
        Link(parent, index);
        _structureDirty = true;
        return new SceneNode(this, index, _generation);
    }

    private void Link(int parent, int index)
    {
        ref var p = ref _parts[parent];
        ref var child = ref _parts[index];
        _slots[index].Parent = parent;
        child.Previous = p.Last;
        child.Next = 0;
        if (p.Last != 0) _parts[p.Last].Next = index;
        else _slots[parent].First = index;
        p.Last = index;
        _basisDirty = true;
        Membership++;
        Queue(index, Edit.Pose);
    }

    private void Detach(int index)
    {
        ref var child = ref _parts[index];
        int parent = _slots[index].Parent;
        ref var p = ref _parts[parent];
        if (child.Previous != 0) _parts[child.Previous].Next = child.Next;
        else _slots[parent].First = child.Next;
        if (child.Next != 0) _parts[child.Next].Previous = child.Previous;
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
            if (!Matrix4x4.Invert(World(to), out var inverse))
                throw new InvalidOperationException("Parent has a singular world matrix.");
            StoreLocal(index, Transform.FromMatrix(World(index) * inverse));
        }
        Detach(index);
        Link(to, index);
    }

    internal void Remove(int root)
    {
        // Removing a pending node can leave a stale index in the queue.
        _pendingGeometry = _hasOtherEdits = true;
        Detach(root);
        var index = root;
        while (true)
        {
            ref var node = ref _slots[index];
            if (node.First != 0)
            {
                index = node.First;
                node.First = _parts[index].Next;
                continue;
            }
            var parent = node.Parent;
            _parts[index].Shown = false;
            Publish(index);
            _materials?.Release(index);
            _states[index] = default;
            node = default;
            _parts[index] = new Part { Next = _free };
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
        ref var node = ref _parts[index];
        if (ReferenceEquals(node.Mesh, mesh)) return;
        if (node.Mesh?.HasBounds != mesh?.HasBounds) _structureDirty = true;
        if (node.Mesh is null || mesh is null) Membership++;
        node.Mesh = mesh;
        Queue(index, Edit.Mesh);
        MarkBounds(index);
    }

    internal void SetVisible(int index, bool visible)
    {
        ref var node = ref _parts[index];
        if (node.Visible == visible) return;
        node.Visible = visible;
        Membership++;
        Queue(index, Edit.Pose);
    }

    internal int Next(int i, bool descend = true, int root = 0)
    {
        if (descend && _slots[i].First != 0) return _slots[i].First;
        while (i != root && _parts[i].Next == 0) i = _slots[i].Parent;
        return i == root ? 0 : _parts[i].Next;
    }

    internal int MaterialBatchSize { get; private set; }
    internal int PoseBatchSize { get; private set; }
    internal bool TranslationOnly { get; private set; }

    private void OrderPoses(Span<int> slots)
    {
        // Only scan the bitset when it costs at most one word per edit.
        // Coalescing guarantees distinct slots. No comparison sort is needed.
        const int WordBits = sizeof(ulong) * 8;
        const int MinimumEdits = 256;
        int length = (_end - 1) / WordBits + 1;
        if (length > slots.Length || slots.Length < MinimumEdits) return;
        if (_poseBits.Length < length) _poseBits = new ulong[(_slots.Length - 1) / WordBits + 1];
        int i = 1;
        while (i < slots.Length && slots[i] > slots[i - 1]) ++i;
        if (i == slots.Length) return;
        var words = _poseBits.AsSpan(0, length);
        words.Clear();
        foreach (int slot in slots) words[slot / WordBits] |= 1UL << slot;
        int n = 0;
        for (i = 0; i < words.Length; ++i)
            for (ulong word = words[i]; word != 0; word &= word - 1)
                slots[n++] = i * WordBits + BitOperations.TrailingZeroCount(word);
    }

    // Material edits and independent leaf poses each have one entry per slot.
    private void PublishBatch(ReadOnlySpan<int> slots)
    {
        if (_pendingGeometry)
        {
            ComposeLeaves(slots);
            TranslationOnly = !_basisDirty;
            WorldUpdates += slots.Length;
        }
        else
        {
            foreach (int index in slots) _states[index].PendingEdit = Edit.None;
        }
        int tail = Math.Min(slots.Length, _journal.Length - _journalWrite);
        slots[..tail].CopyTo(_journal.AsSpan(_journalWrite));
        slots[tail..].CopyTo(_journal);
        _journalWrite += slots.Length;
        if (_journalWrite >= _journal.Length) _journalWrite -= _journal.Length;
        Version += slots.Length;
        MaterialBatchSize = _pendingGeometry ? 0 : slots.Length;
        PoseBatchSize = _pendingGeometry ? slots.Length : 0;
        if (_pendingGeometry) GeometryVersion = Version;
        _earliest = Math.Max(_earliest, Version - _journal.Length);
    }

    internal void Resolve()
    {
        if (_pending.Count == 0) return;
        // Amortize the span copies over at least four cache lines of indices.
        const int BulkThreshold = 4 * 64 / sizeof(int);
        if ((!_pendingGeometry || !_hasOtherEdits) && _pending.Count >= BulkThreshold)
        {
            var slots = CollectionsMarshal.AsSpan(_pending);
            // Translation-only batches do not gather four sibling bases.
            // Preserve input order and let the GPU scatter the unique offsets.
            if (_pendingGeometry && _basisDirty) OrderPoses(slots);
            PublishBatch(slots);
            _hasOtherEdits = _basisDirty = _pendingGeometry = false;
            _pending.Clear();
            return;
        }
        _hasOtherEdits = _pendingGeometry = false;
        foreach (int index in _pending)
        {
            ref var state = ref _states[index];
            var edit = state.PendingEdit;
            if (edit == Edit.None) continue;
            if (edit != Edit.Pose)
            {
                state.PendingEdit = Edit.None;
                if (edit == Edit.Material) Log(index);
                else Publish(index);
                continue;
            }

            // Edits can arrive child first. Resolve the highest dirty ancestor once.
            int root = index;
            for (int p = _slots[index].Parent; p != 0; p = _slots[p].Parent)
                if (_states[p].PendingEdit == Edit.Pose) root = p;
            for (int i = root; i != 0; i = Next(i, root: root))
            {
                ref var node = ref _slots[i];
                ref readonly var parent = ref _slots[node.Parent];
                Compose(i, ref node, parent);
                _parts[i].Shown = _parts[i].Visible && _parts[node.Parent].Shown;
                _states[i].PendingEdit = Edit.None;
                WorldUpdates++;
                MarkBounds(i);
                Publish(i);
            }
        }
        _basisDirty = false;
        _pending.Clear();
    }
}
