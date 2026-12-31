using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Collects a single line of items before submitting them to the current ImGui window.</summary>
/// <remarks>Keep one local per row. Pass it by ref and do not overwrite it while a result is live.</remarks>
public ref struct DeferredRow
{
    /// <summary>Maximum number of declarations, including spacers.</summary>
    public const int Capacity = 16;

    [InlineArray(Capacity)]
    private struct Items
    {
        private RowItem _first;
    }

    private Items _items;
    private int _count;
    private readonly float _gap;
    private RowState _state;

    /// <summary>Sets spacing in current ImGui coordinates, rounded to whole pixels.</summary>
    public DeferredRow(float gap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        if (!float.IsFinite(gap))
            throw new ArgumentOutOfRangeException(nameof(gap));

        _gap = MathF.Round(gap);
    }

    /// <summary>Records unformatted single-line text.</summary>
    public void Text(string text)
    {
        ValidateLabel(text);
        Append(new RowItem { Kind = ItemKind.Text, Label = text });
    }

    /// <summary>Shares the remaining horizontal space in proportion to positive weights.</summary>
    public void Spacer(int weight = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
        Append(new RowItem { Kind = ItemKind.Spacer, Weight = weight });
    }

    /// <summary>Records a native button. Use a stable ### suffix for a changing caption.</summary>
    /// <returns>A borrowed result readable after <see cref="Draw"/> completes.</returns>
    [UnscopedRef]
    public RowButton Button(string label, bool disabled = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        ValidateLabel(label);
        Append(new RowItem { Kind = ItemKind.Button, Label = label, Disabled = disabled });
        return new RowButton(in _state, in _items[_count - 1]);
    }

    /// <summary>Measures and submits the row once, stacking items if the row is too narrow.</summary>
    public void Draw()
    {
        EnsureCollecting();
        _state = RowState.Drawing;
        Span<RowItem> items = _items[.._count];
        if (!items.IsEmpty)
            Submit(items, _gap);
        _state = RowState.Complete;
    }

    private static void Submit(Span<RowItem> items, float gap)
    {
        var padding = ImGui.GetStyle().FramePadding;
        var hasContent = false;
        foreach (ref var item in items)
        {
            if (item.Kind == ItemKind.Spacer)
                continue;

            hasContent = true;
            var button = item.Kind == ItemKind.Button;
            var width = ImGui.CalcTextSize(item.Label!, button).X;
            item.Width = button ? MathF.Max(1, MathF.Ceiling(width + 2 * padding.X)) : width;
        }

        if (!hasContent)
            return;

        var horizontal = RowLayout.Arrange(items, ImGui.GetContentRegionAvail().X, gap);
        using var group = ImGuiRaii.Group();
        using var unwrapped = ImGuiRaii.TextWrapPos(-1);
        using var spacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        var first = true;
        foreach (ref var item in items)
        {
            if (!horizontal && item.Kind == ItemKind.Spacer)
                continue;

            if (horizontal && !first)
                ImGui.SameLine(0, gap);
            first = false;
            switch (item.Kind)
            {
                case ItemKind.Spacer:
                    ImGui.Dummy(new Vector2(item.Width, 0));
                    break;
                case ItemKind.Text:
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(item.Label!);
                    break;
                case ItemKind.Button:
                    using (ImGuiRaii.Disabled(disabled: item.Disabled))
                    {
                        item.Clicked = ImGui.Button(item.Label!, new Vector2(item.Width, 0));
                        item.Min = ImGui.GetItemRectMin();
                        item.Max = ImGui.GetItemRectMax();
                    }

                    break;
            }
        }
    }

    private static void ValidateLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0)
            throw new ArgumentException("Expected a single line without embedded NUL.", nameof(label));
    }

    private void Append(RowItem item)
    {
        EnsureCollecting();
        if (_count == Capacity)
            throw new InvalidOperationException("Row capacity exceeded. Split the row.");

        _items[_count++] = item;
    }

    private readonly void EnsureCollecting()
    {
        if (_state != RowState.Collecting)
            throw new InvalidOperationException("This row has already been submitted.");
    }
}

internal enum RowState : byte
{
    Collecting,
    Drawing,
    Complete,
}

/// <summary>A borrowed snapshot of a button in a locally deferred row.</summary>
public readonly ref struct RowButton
{
    private readonly ref readonly RowState _state;
    private readonly ref readonly RowItem _item;

    internal RowButton(ref readonly RowState state, ref readonly RowItem item)
    {
        _state = ref state;
        _item = ref item;
    }

    /// <summary>Whether the native button was activated in this draw.</summary>
    public bool Clicked => Result.Clicked;

    /// <summary>Top-left screen coordinate reported by ImGui.</summary>
    public Vector2 Min => Result.Min;

    /// <summary>Bottom-right screen coordinate reported by ImGui.</summary>
    public Vector2 Max => Result.Max;

    private ref readonly RowItem Result
    {
        get
        {
            if (Unsafe.IsNullRef(in _state) || _state != RowState.Complete)
                throw new InvalidOperationException("Call Draw before reading button results.");
            return ref _item;
        }
    }
}
