using System.Numerics;
using System.Text;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

// One entry per reusable declaration position, never a dictionary of past translations.
internal struct TextMeasurements
{
    // Keep short native captions in the same slot as the measured size.
    private const int CaptionBytes = 64;

    private unsafe struct Entry
    {
        internal string? Text;
        internal Vector2 Size;
        internal bool HideId;
        internal bool Encoded;
        internal fixed byte Caption[CaptionBytes];
    }

    private Entry[]? _entries;
    private ImFontBakedPtr _baked;
    private uint _fontId, _bakedId, _fallback;
    private int _atlasRevision;
    private float _size, _density, _dpi;

    internal void Reserve(int count)
    {
        if (count > (_entries?.Length ?? 0))
            Array.Resize(ref _entries, count);
    }

    internal void Clear()
    {
        if (_entries is not null) Array.Clear(_entries);
        _baked = default;
    }

    internal void Prepare(LayoutData data, ImGuiStylePtr style)
    {
        if ((_entries?.Length ?? 0) < data.Items.Count)
            Reserve(data.Items.Capacity);

        var baked = ImGui.GetFontBaked();
        var font = baked.ContainerFont;
        var size = ImGui.GetFontSize();
        if (_baked == baked && _fontId == font.FontId && _bakedId == baked.BakedId &&
            _size == size && _density == baked.RasterizerDensity && _dpi == style.FontScaleDpi &&
            _fallback == font.FallbackChar && _atlasRevision == font.ContainerAtlas.TexNextUniqueID)
            return;

        // The previous pointer is an identity token only. Never dereference a past bake.
        Clear();
        _baked = baked;
        _fontId = font.FontId;
        _bakedId = baked.BakedId;
        _size = size;
        _density = baked.RasterizerDensity;
        _dpi = style.FontScaleDpi;
        _fallback = font.FallbackChar;
        _atlasRevision = font.ContainerAtlas.TexNextUniqueID;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly Vector2 Measure(int index, string text, bool hideId)
    {
        ref var entry = ref _entries![index];
        if (entry.Text != text || entry.HideId != hideId)
        {
            entry.Size = MeasureChanged(ref entry, text, hideId);
            entry.Text = text;
            entry.HideId = hideId;
        }
        return entry.Size;
    }

    private static unsafe Vector2 MeasureChanged(ref Entry entry, string text, bool hideId)
    {
        entry.Encoded = hideId && text.Length < CaptionBytes && Encoding.UTF8.GetByteCount(text) < CaptionBytes;
        if (!entry.Encoded) return ImGui.CalcTextSize(text, hideId);

        fixed (byte* caption = entry.Caption)
        {
            var count = Encoding.UTF8.GetBytes(text, new Span<byte>(caption, CaptionBytes));
            caption[count] = 0;
            return ImGui.CalcTextSize(caption, hideId);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly unsafe bool Button(int index, string label, float width)
    {
        ref var entry = ref _entries![index];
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
