using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

// One entry per reusable declaration position, never a dictionary of past translations.
internal struct TextMeasurements
{
    private struct Entry
    {
        internal string? Text;
        internal Vector2 Size;
        internal bool HideId;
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
            entry.Size = ImGui.CalcTextSize(text, hideId);
            entry.Text = text;
            entry.HideId = hideId;
        }
        return entry.Size;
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
