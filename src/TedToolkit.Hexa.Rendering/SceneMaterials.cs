using System.Numerics;
using System.Runtime.CompilerServices;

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
        if (Surface(index).Same(value)) return;
        (_materials ??= new MaterialStore(Capacity)).Write(index, value);
        Queue(index, Edit.Material);
    }

    // All keys are internal to one scene. Zero is the implicit white surface.
    private sealed class MaterialStore(int capacity)
    {
        private struct Entry
        {
            internal Material Value;
            internal int Users, Next;
        }

        private int[] _keys = new int[capacity];
        private Entry[] _entries = [];
        private int[] _heads = [];
        private int _end, _free;
        private Material[]? _direct;

        internal long Bytes => ((long)_keys.Length + _heads.Length) * sizeof(int)
            + (long)_entries.Length * Unsafe.SizeOf<Entry>()
            + (long)(_direct?.Length ?? 0) * Unsafe.SizeOf<Material>();

        internal ref readonly Material Read(int index)
        {
            if (_direct is not null) return ref _direct[index];
            int key = _keys[index];
            if (key == 0) return ref White;
            return ref _entries[key - 1].Value;
        }

        internal void Resize(int size)
        {
            if (_direct is null)
            {
                Array.Resize(ref _keys, size);
                return;
            }

            // A small, initially diverse scene can grow into a repetitive assembly.
            var old = _direct;
            _direct = null;
            _keys = new int[size];
            for (int i = 1; i < old.Length; ++i)
                if (old[i] != White) Write(i, old[i]);
        }

        internal void Write(int index, in Material value)
        {
            if (_direct is not null)
            {
                _direct[index] = value;
                return;
            }
            if (value.Same(White))
            {
                Release(index);
                return;
            }

            int bucket = _heads.Length == 0 ? -1 : Bucket(value);
            int match = Find(value, bucket);
            int old = _keys[index];
            if (match != 0)
            {
                if (old != 0) Drop(old);
                _entries[match - 1].Users++;
                _keys[index] = match;
                return;
            }

            // Only an unshared value with no existing match can change in place.
            if (old != 0)
            {
                ref var entry = ref _entries[old - 1];
                if (entry.Users == 1)
                {
                    if (bucket >= 0)
                    {
                        int previous = Bucket(entry.Value);
                        if (previous != bucket)
                        {
                            Unlink(old, previous);
                            Link(old, bucket);
                        }
                    }
                    entry.Value = value;
                    return;
                }
                entry.Users--;
            }
            Insert(index, value, bucket);
        }

        private void Insert(int index, in Material value, int bucket)
        {
            int key;
            if (_free != 0)
            {
                key = _free;
                _free = _entries[key - 1].Next;
            }
            else
            {
                if (_end == _entries.Length)
                {
                    if (!Grow())
                    {
                        _direct![index] = value;
                        return;
                    }
                    if (_heads.Length > 0) bucket = Bucket(value);
                }
                key = ++_end;
            }
            _entries[key - 1] = new Entry { Value = value, Users = 1 };
            if (bucket >= 0) Link(key, bucket);
            _keys[index] = key;
        }

        internal void Release(int index)
        {
            if (_direct is not null)
            {
                _direct[index] = White;
                return;
            }
            int key = _keys[index];
            if (key == 0) return;
            _keys[index] = 0;
            Drop(key);
        }

        private void Drop(int key)
        {
            ref var entry = ref _entries[key - 1];
            if (--entry.Users != 0) return;
            if (_heads.Length > 0) Unlink(key, Bucket(entry.Value));
            entry.Value = default;
            entry.Next = _free;
            _free = key;
        }

        private int Find(in Material value, int bucket)
        {
            if (bucket < 0)
            {
                for (int i = 0; i < _end; ++i)
                    if (_entries[i].Users != 0 && _entries[i].Value.Same(value)) return i + 1;
                return 0;
            }
            for (int k = _heads[bucket]; k != 0; k = _entries[k - 1].Next)
                if (_entries[k - 1].Value.Same(value)) return k;
            return 0;
        }

        private int Bucket(in Material value)
        {
            // Fold field hashes using the FNV prime. Mix the upper float bits
            // into the low bits used by the power-of-two bucket mask.
            const uint prime = 16777619;
            unchecked
            {
                var color = value.BaseColor;
                uint hash = (uint)color.X.GetHashCode();
                hash = hash * prime ^ (uint)color.Y.GetHashCode();
                hash = hash * prime ^ (uint)color.Z.GetHashCode();
                hash = hash * prime ^ (uint)value.Metallic.GetHashCode();
                hash = hash * prime ^ (uint)value.Roughness.GetHashCode();
                hash = hash * prime ^ (value.IsPhysical ? 1u : 0u);
                if (value.Maps is { } maps) hash ^= (uint)RuntimeHelpers.GetHashCode(maps);
                hash = (hash ^ (hash >> 16)) * prime;
                return (int)(hash ^ (hash >> 16)) & (_heads.Length - 1);
            }
        }

        private void Unlink(int key, int bucket)
        {
            ref int link = ref _heads[bucket];
            while (link != key) link = ref _entries[link - 1].Next;
            link = _entries[key - 1].Next;
        }

        private void Link(int key, int bucket)
        {
            _entries[key - 1].Next = _heads[bucket];
            _heads[bucket] = key;
        }

        private bool Grow()
        {
            const int LinearLimit = 8;
            int count = Math.Max(1, checked(_end * 2));
            int buckets = count > LinearLimit ? count : 0;
            long bytes = ((long)_keys.Length + buckets) * sizeof(int) + (long)count * Unsafe.SizeOf<Entry>();
            if (bytes > (long)_keys.Length * Unsafe.SizeOf<Material>())
            {
                var values = new Material[_keys.Length];
                for (int i = 0; i < values.Length; ++i) values[i] = Read(i);
                _direct = values;
                _keys = _heads = [];
                _entries = [];
                _end = 0;
                return false;
            }

            Array.Resize(ref _entries, count);
            if (buckets > 0)
            {
                _heads = new int[buckets];
                // Growth is possible only when all existing entries are live.
                for (int key = 1; key <= _end; ++key) Link(key, Bucket(_entries[key - 1].Value));
            }
            return true;
        }
    }
}
