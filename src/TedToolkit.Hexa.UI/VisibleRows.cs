using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI;

/// <summary>Native fixed-height list clipping without iterator objects or callbacks.</summary>
public readonly ref struct VisibleRows
{
    private readonly int _count;
    private readonly float _height;

    internal VisibleRows(int count, float height)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (!float.IsFinite(height) || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height));
        _count = count;
        _height = height;
    }

    /// <summary>Starts native clipping. Use foreach so early exits end the clipper.</summary>
    public Enumerator GetEnumerator() => WindowScope.Hidden ? default : new(_count, _height);

    /// <summary>Owns a native clipper until the foreach loop exits. Do not copy.</summary>
    public ref struct Enumerator
    {
        private ImGuiListClipperPtr _clipper;
        private int _end;

        internal Enumerator(int count, float height)
        {
            _clipper = ImGui.ImGuiListClipper();
            _clipper.Begin(count, height);
            Current = -1;
        }

        /// <summary>The current zero-based item index.</summary>
        public int Current { get; private set; }

        /// <summary>Advances to the next visible or keyboard navigation item.</summary>
        public bool MoveNext()
        {
            if (_clipper.IsNull)
                return false;

            if (Current + 1 < _end)
            {
                Current++;
                return true;
            }

            if (!_clipper.Step())
            {
                Dispose();
                return false;
            }

            Current = _clipper.DisplayStart;
            _end = _clipper.DisplayEnd;
            return true;
        }

        /// <summary>Advances the cursor over the remainder and releases native storage.</summary>
        public void Dispose()
        {
            if (_clipper.IsNull)
                return;

            _clipper.End();
            _clipper.Destroy();
            _clipper = default;
        }
    }
}
