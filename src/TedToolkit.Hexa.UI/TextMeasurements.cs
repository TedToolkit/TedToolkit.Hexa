using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

// Keep recent measurements per position, independent of layout geometry.
internal struct TextMeasurements
{
    // Keep short native captions in the same slot as the measured size.
    private const int CaptionBytes = 64;
    // Four entries cover two languages combined with two visibility states.
    // Limit the extra storage for large lists to a fixed per-container budget.
    private const int MaxHistory = 4;
    private const int HistoryBudgetBytes = 4 * 1024;

    private unsafe struct Entry
    {
        internal string? Text;
        internal Vector2 Size;
        internal bool HideId;
        internal bool Encoded;
        // Only the first entry at each position uses these offsets.
        internal byte Active, Next;
        internal fixed byte Caption[CaptionBytes];
    }

    private Entry[]? _entries;
    private int _history, _capacity;
    private ImFontBakedPtr _baked;
    private uint _fontId, _bakedId, _fallback;
    private int _atlasRevision;
    private float _size, _density, _dpi;

    internal void Reserve(int count)
    {
        if (count <= _capacity) return;
        var extra = Math.Min((long)count * (MaxHistory - 1), HistoryBudgetBytes / Unsafe.SizeOf<Entry>());
        _entries = new Entry[checked(count + (int)extra)];
        _capacity = count;
        _history = MaxHistory;
    }

    internal void Clear()
    {
        if (_entries is not null) Array.Clear(_entries);
        _baked = default;
    }

    internal void Prepare(LayoutData data, ImGuiContextPtr context)
    {
        var count = data.Items.Count;
        if (count == 0) return;
        if (_capacity < count) Reserve(data.Items.Capacity);
        // Reserve() can preallocate a large list for a small toolbar. Only shrink
        // the history when the actual declarations need that space.
        if (count * _history > _entries!.Length)
        {
            _history = _entries.Length / count;
            _baked = default; // The new stride invalidates every old index.
        }

        var baked = context.FontBaked;
        var font = baked.ContainerFont;
        var size = context.FontSize;
        if (_baked == baked && _fontId == font.FontId && _bakedId == baked.BakedId &&
            _size == size && _density == baked.RasterizerDensity && _dpi == context.Style.FontScaleDpi &&
            _fallback == font.FallbackChar && _atlasRevision == font.ContainerAtlas.TexNextUniqueID)
            return;

        // The previous pointer is an identity token only. Never dereference a past bake.
        Clear();
        _baked = baked;
        _fontId = font.FontId;
        _bakedId = baked.BakedId;
        _size = size;
        _density = baked.RasterizerDensity;
        _dpi = context.Style.FontScaleDpi;
        _fallback = font.FallbackChar;
        _atlasRevision = font.ContainerAtlas.TexNextUniqueID;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly Vector2 Measure(int index, string text, bool hideId)
    {
        var start = index * _history;
        ref var head = ref _entries![start];
        // Captions are immutable. A different instance is always safe to
        // measure, even when its visible text happens to be identical.
        for (var i = 0; i < _history; i++)
        {
            ref var entry = ref _entries[start + i];
            if (!ReferenceEquals(entry.Text, text) || entry.HideId != hideId) continue;
            head.Active = (byte)i;
            return entry.Size;
        }

        head.Active = head.Next;
        if (++head.Next == _history) head.Next = 0;
        ref var target = ref _entries[start + head.Active];
        target.Size = MeasureChanged(ref target, text, hideId);
        target.Text = text;
        target.HideId = hideId;
        return target.Size;
    }

    private readonly unsafe Vector2 MeasureChanged(ref Entry entry, string text, bool hideId)
    {
        entry.Encoded = false;
        if (!hideId) return ImGui.CalcTextSize(text, false);

        fixed (byte* caption = entry.Caption)
        {
            // Only read the live table during this scan. The native fallback
            // may load missing glyphs and grow the table.
            var context = LayoutStorage.ActiveContext;
            ref var advances = ref context.FontBaked.IndexAdvanceX;
            var scale = context.FontBakedScale;
            var width = 0f;
            // ASCII is its own UTF-8 encoding. Accumulate the high bits
            // while copying so ordinary captions need only one pass.
            const int asciiMax = 0x7f;
            var combined = 0;
            // Capacity limits reuse of UTF-8 bytes, never the measured width.
            var mayFit = text.Length < CaptionBytes;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '#' && i + 1 < text.Length && text[i + 1] == '#')
                {
                    // Stop measuring, but encode the entire label for the native ID.
                    combined = int.MaxValue;
                    break;
                }
                if (c >= advances.Size || advances.Data[c] < 0 || c < ' ' || char.IsSurrogate(c))
                {
                    entry.Encoded = mayFit && TryEncode(caption, text);
                    return entry.Encoded ? ImGui.CalcTextSize(caption, true) : ImGui.CalcTextSize(text, true);
                }
                width += advances.Data[c] * scale;
                combined |= c;
                if (mayFit) caption[i] = unchecked((byte)c);
            }
            if (mayFit)
            {
                entry.Encoded = combined <= asciiMax || TryEncode(caption, text);
                if (combined <= asciiMax) caption[text.Length] = 0;
            }

            // Match Dear ImGui 1.92.2b CalcTextSize, including fractional scales.
            // https://github.com/ocornut/imgui/blob/v1.92.2b/imgui.cpp#L5522-L5544
            const float roundingBias = 0.99999f;
            return new(MathF.Truncate(width + roundingBias), _size);
        }
    }

    private static unsafe bool TryEncode(byte* caption, string text)
    {
        // A partial UTF-8 sequence must never be submitted, even in a hidden ID.
        var buffer = new Span<byte>(caption, CaptionBytes - 1);
        if (Utf8.FromUtf16(text, buffer, out _, out var count) != OperationStatus.Done) return false;
        caption[count] = 0;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly unsafe bool Button(int index, string label, float width)
    {
        var start = index * _history;
        ref var entry = ref _entries![start + _entries[start].Active];
        var size = new Vector2(width, 0);
        if (!entry.Encoded) return ImGui.Button(label, size);
        fixed (byte* caption = entry.Caption)
            return ImGui.Button(caption, size);
    }

    internal readonly Vector2 Literal(int index, in RowItem item)
    {
        if (item.FontSize == 0) return Measure(index, item.Label!, false);
        // A local override may select a different bake from the surrounding container.
        using var font = ImGuiRaii.Font(default, item.FontSize);
        return ImGui.CalcTextSize(item.Label!);
    }

    internal readonly float ButtonWidth(int index, in RowItem item, float padding)
    {
        var text = Measure(index, item.Action.Button.MeasuredCaption, true);
        return MathF.Max(item.Width, MathF.Max(1, MathF.Ceiling(text.X + 2 * padding)));
    }
}
