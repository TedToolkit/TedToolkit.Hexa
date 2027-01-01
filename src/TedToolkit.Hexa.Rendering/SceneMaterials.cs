using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

public sealed partial class Scene
{
    private static readonly Material White = Material.Simple(Vector4.One);
    private MaterialStore? _materials;

    internal ref readonly Material Surface(int index)
    {
        if (_materials is null) return ref White;
        return ref _materials.Read(index);
    }

    internal void SetMaterial(int index, in Material value)
    {
        if (_materials is null)
        {
            if (value.Same(White)) return;
            _materials = new MaterialStore(_states);
        }
        if (_materials.Write(index, value)) Queue(index, Edit.Material);
    }

    // All keys are internal to one scene. Zero is the implicit white surface.
    private sealed class MaterialStore(NodeState[] states)
    {
        // One vector holds seven tagged keys and a nonnegative overflow count.
        // Empty lanes are zero. A negative tag cannot match the counter.
        private const int GroupWidth = 8;
        private const int Overflow = GroupWidth - 1;
        private const uint Lanes = (1u << Overflow) - 1;
        private const int Occupied = int.MinValue;

        // A live entry records its exact cell, even while shared. A negative
        // cell is the complement of a spill location. A free entry stores
        // the negated next free key in Count and owns no material.
        private struct Owner
        {
            public int Count;
            public int Cell;
        }

        private Material[] _values = [];
        private Owner[] _owners = [];
        private NodeState[] _nodes = states;
        private int[] _cells = [];
        private int _end, _free;
        private int _lastKey, _keyBits, _keyMask;
        private Material[]? _direct;

        internal long Bytes => (long)_cells.Length * sizeof(int)
            + (long)_values.Length * (Unsafe.SizeOf<Material>() + Unsafe.SizeOf<Owner>())
            + (long)(_direct?.Length ?? 0) * Unsafe.SizeOf<Material>();

        internal ref readonly Material Read(int index)
        {
            if (_direct is not null) return ref _direct[index];
            int key = _nodes[index].Key;
            if (key == 0) return ref White;
            return ref _values[key - 1];
        }

        internal void Resize(NodeState[] nodes)
        {
            _nodes = nodes;
            if (_direct is null) return;

            var old = _direct;
            _direct = null;
            // Switching to direct storage cleared every inline key.
            for (int i = 1; i < old.Length; ++i)
                if (old[i] != White) Write(i, old[i]);
        }

        internal bool Write(int index, in Material value)
        {
            if (_direct is not null)
            {
                ref var current = ref _direct[index];
                if (current.Same(value)) return false;
                current = value;
                return true;
            }

            // Compare a repeated finish once. Canonical keys let a hit tell
            // us whether this node changed without reading its old material.
            int old = _nodes[index].Key;
            int match = _lastKey;
            int bucket = -1;
            if (match == 0 || !_values[match - 1].Same(value))
            {
                if (old != 0 && old != match && _values[old - 1].Same(value)) return false;
                if (value.Same(White))
                {
                    if (old == 0) return false;
                    _nodes[index].Key = 0;
                    Drop(old);
                    return true;
                }
                bucket = _cells.Length == 0 ? -1 : Bucket(value);
                // A vacant home lane, no spill and no matching tag prove absence.
                // Reuse that load to relocate an exclusive entry. Tag collisions
                // and spilled groups still take the full equality probe.
                if (bucket >= 0 && old != 0 && _owners[old - 1].Count == 1)
                {
                    int offset = bucket & _keyMask;
                    var cells = Cells(offset);
                    int tag = (bucket & ~_keyMask) | Occupied;
                    uint free = Vector256.Equals(cells, Vector256<int>.Zero).ExtractMostSignificantBits();
                    if ((free & Lanes) != 0 && (free & (1u << Overflow)) != 0 &&
                        !Vector256.EqualsAny(cells & Vector256.Create(~_keyMask), Vector256.Create(tag)))
                    {
                        Unlink(old);
                        int cell = offset + BitOperations.TrailingZeroCount(free);
                        _cells[cell] = tag | old;
                        _owners[old - 1].Cell = cell;
                        _lastKey = old;
                        _values[old - 1] = value;
                        return true;
                    }
                }
                match = Find(value, bucket);
            }
            if (match != 0)
            {
                if (match == old) return false;
                if (old != 0) Drop(old);
                _owners[match - 1].Count++;
                _nodes[index].Key = _lastKey = match;
                return true;
            }

            // Only an unshared value with no existing match can change in place.
            if (old != 0)
            {
                ref var users = ref _owners[old - 1].Count;
                ref var entry = ref _values[old - 1];
                if (users == 1)
                {
                    if (bucket >= 0)
                    {
                        Unlink(old);
                        Link(old, bucket);
                    }
                    _lastKey = old;
                    entry = value;
                    return true;
                }
                users--;
            }
            Insert(index, value, bucket);
            return true;
        }

        private void Insert(int index, in Material value, int bucket)
        {
            int key;
            if (_free != 0)
            {
                key = _free;
                _free = -_owners[key - 1].Count;
            }
            else
            {
                if (_end == _values.Length)
                {
                    if (!Grow())
                    {
                        _direct![index] = value;
                        return;
                    }
                    if (_cells.Length > 0) bucket = Bucket(value);
                }
                key = ++_end;
            }
            _values[key - 1] = value;
            _owners[key - 1].Count = 1;
            if (bucket >= 0) Link(key, bucket);
            _nodes[index].Key = _lastKey = key;
        }

        internal void Release(int index)
        {
            if (_direct is not null)
            {
                _direct[index] = White;
                return;
            }
            int key = _nodes[index].Key;
            if (key == 0) return;
            _nodes[index].Key = 0;
            Drop(key);
        }

        private void Drop(int key)
        {
            ref var entry = ref _values[key - 1];
            ref var users = ref _owners[key - 1].Count;
            if (users > 1)
            {
                users--;
                return;
            }
            if (key == _lastKey) _lastKey = 0;
            if (_cells.Length > 0) Unlink(key);
            entry = default;
            users = -_free;
            _free = key;
        }

        private int Find(in Material value, int bucket)
        {
            if (bucket < 0)
            {
                for (int i = 0; i < _end; ++i)
                    if (_owners[i].Count > 0 && _values[i].Same(value)) return i + 1;
                return 0;
            }
            int offset = bucket & _keyMask;
            int tag = (bucket & ~_keyMask) | Occupied;
            int start = offset;
            do
            {
                var cells = Cells(offset);
                var tags = cells & Vector256.Create(~_keyMask);
                uint hits = Vector256.Equals(tags, Vector256.Create(tag)).ExtractMostSignificantBits();
                while (hits != 0)
                {
                    int key = _cells[offset + BitOperations.TrailingZeroCount(hits)] & _keyMask;
                    if (_values[key - 1].Same(value)) return key;
                    hits &= hits - 1;
                }
                if (_cells[offset + Overflow] == 0) return 0;
                offset = (offset + GroupWidth) & _keyMask;
            } while (offset != start);
            return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Bucket(in Material value)
        {
            // Fibonacci hashing uses the high product bits. Nearby roughness
            // values often share all the low bits of their floating-point encoding.
            const uint goldenRatio = 0x9E3779B9;
            const uint prime = 16777619;
            unchecked
            {
                var color = value.BaseColor;
                uint hash;
                if (value.IsPhysical)
                {
                    // Validated physical factors are finite and nonnegative.
                    // Shift away the sign so either encoding of zero is equal.
                    uint red = BitConverter.SingleToUInt32Bits(color.X);
                    uint green = BitConverter.SingleToUInt32Bits(color.Y);
                    uint blue = BitConverter.SingleToUInt32Bits(color.Z);
                    uint metal = BitConverter.SingleToUInt32Bits(value.Metallic);
                    uint rough = BitConverter.SingleToUInt32Bits(value.Roughness);
                    hash = (red * prime + green) * prime + blue;
                    hash = (hash * prime + metal) * prime + rough;
                    hash = (hash << 1) | 1;
                }
                else
                {
                    hash = ((uint)color.X.GetHashCode() * prime + (uint)color.Y.GetHashCode()) * prime +
                        (uint)color.Z.GetHashCode();
                }
                if (value.Maps is { } maps) hash ^= (uint)RuntimeHelpers.GetHashCode(maps);
                uint product = hash * goldenRatio;
                // Low bits select the aligned group. Keep the remaining
                // hash bits to filter candidates before dereferencing a value.
                return (int)(BitOperations.RotateLeft(product, _keyBits) & int.MaxValue) & ~Overflow;
            }
        }

        private Vector256<int> Cells(int offset) =>
            MemoryMarshal.Cast<int, Vector256<int>>(_cells.AsSpan())[offset / GroupWidth];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Unlink(int key)
        {
            // Only spilled keys need to revisit prior groups to repair their counts.
            int cell = _owners[key - 1].Cell;
            if (cell < 0)
            {
                cell = ~cell;
                int offset = Bucket(_values[key - 1]) & _keyMask;
                while (offset != (cell & ~Overflow))
                {
                    _cells[offset + Overflow]--;
                    offset = (offset + GroupWidth) & _keyMask;
                }
            }
            _cells[cell] = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Link(int key, int bucket)
        {
            int offset = bucket & _keyMask;
            while (true)
            {
                var empty = Vector256.Equals(Cells(offset), Vector256<int>.Zero);
                uint free = empty.ExtractMostSignificantBits() & Lanes;
                if (free != 0)
                {
                    int cell = offset + BitOperations.TrailingZeroCount(free);
                    _cells[cell] = (bucket & ~_keyMask) | Occupied | key;
                    _owners[key - 1].Cell = offset == (bucket & _keyMask) ? cell : ~cell;
                    return;
                }
                _cells[offset + Overflow]++;
                offset = (offset + GroupWidth) & _keyMask;
            }
        }

        private bool Grow()
        {
            const int LinearLimit = 8;
            int count = Math.Max(1, checked(_end * 2));
            // At most one live key per two index words, including overflow counters.
            int buckets = count > LinearLimit ? checked(count * 2) : 0;
            long bytes = (long)buckets * sizeof(int) + (long)count * (Unsafe.SizeOf<Material>() + Unsafe.SizeOf<Owner>());
            if (count > NodeState.MaxKey || bytes > (long)_nodes.Length * Unsafe.SizeOf<Material>())
            {
                var values = new Material[_nodes.Length];
                for (int i = 0; i < values.Length; ++i)
                {
                    values[i] = Read(i);
                    _nodes[i].Key = 0;
                }
                _lastKey = 0;
                _direct = values;
                _cells = [];
                _values = [];
                _owners = [];
                _end = 0;
                return false;
            }

            Array.Resize(ref _values, count);
            Array.Resize(ref _owners, count);
            if (buckets > 0)
            {
                _cells = new int[buckets];
                _keyMask = buckets - 1;
                _keyBits = BitOperations.Log2((uint)buckets);
                // Growth is possible only when all existing entries are live.
                for (int key = 1; key <= _end; ++key) Link(key, Bucket(_values[key - 1]));
            }
            return true;
        }
    }
}
