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
        Queue(index, false);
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
            Release(index);
            if (value.Same(White)) return;
            int key = Find(value);
            if (key == 0)
            {
                if (_free != 0)
                {
                    key = _free;
                    _free = _entries[key - 1].Next;
                }
                else
                {
                    if (_end == _entries.Length && !Grow())
                    {
                        _direct![index] = value;
                        return;
                    }
                    key = ++_end;
                }
                _entries[key - 1].Value = value;
                if (_heads.Length > 0) Link(key);
            }
            _entries[key - 1].Users++;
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
            ref var entry = ref _entries[key - 1];
            if (--entry.Users != 0) return;
            if (_heads.Length > 0)
            {
                ref int link = ref Bucket(entry.Value);
                while (link != key) link = ref _entries[link - 1].Next;
                link = entry.Next;
            }
            entry.Value = default; // Drop the borrowed map reference immediately.
            entry.Next = _free;
            _free = key;
        }

        private int Find(in Material value)
        {
            if (_heads.Length == 0)
            {
                for (int i = 0; i < _end; ++i)
                    if (_entries[i].Users != 0 && _entries[i].Value.Same(value)) return i + 1;
                return 0;
            }
            for (int k = Bucket(value); k != 0; k = _entries[k - 1].Next)
                if (_entries[k - 1].Value.Same(value)) return k;
            return 0;
        }

        private ref int Bucket(in Material value) => ref _heads[value.GetHashCode() & (_heads.Length - 1)];

        private void Link(int key)
        {
            ref var entry = ref _entries[key - 1];
            ref int head = ref Bucket(entry.Value);
            entry.Next = head;
            head = key;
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
                for (int key = 1; key <= _end; ++key) Link(key);
            }
            return true;
        }
    }
}
