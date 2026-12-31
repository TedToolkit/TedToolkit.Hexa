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
    private const int MinimumEditorFrameWidths = 3;

    [InlineArray(Capacity)]
    private struct Items
    {
        private RowItem _first;
    }

    private Items _items;
    private int _count;
    private readonly float? _gap;
    private RowState _state;

    /// <summary>Uses the host spacing unless an explicit gap is supplied.</summary>
    public DeferredRow(float? gap) => _gap = LayoutGap.Validate(gap);

    /// <summary>Records unformatted single-line text.</summary>
    public void Text(string text, Vector4? color = null)
    {
        ValidateLabel(text);
        Append(new RowItem { Kind = ItemKind.Text, Label = text, TextColor = color });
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
    public RowButton Button(string label)
    {
        ValidateLabel(label);
        ref var item = ref Append(new RowItem { Kind = ItemKind.Button, Action = new() { Button = new(label) } });
        return new RowButton(new(in _state, ref item.Action));
    }

    /// <summary>Queues a flexible single-line input with a hidden ## ID and a value snapshot.</summary>
    [UnscopedRef]
    public RowInput Edit(TextInputBuilder editor, string value)
    {
        editor.Validate(value, true);
        ref var item = ref Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1 });
        return new RowInput(new(in _state, ref item));
    }

    /// <summary>Measures and submits the row once, stacking items if the row is too narrow.</summary>
    public void Draw(float? width = null)
    {
        EnsureCollecting();
        _state = RowState.Drawing;
        Span<RowItem> items = _items[.._count];
        if (!items.IsEmpty)
            Submit(items, _gap, Layout.AvailableWidth(width));
        _state = RowState.Complete;
    }

    private static void Submit(Span<RowItem> items, float? gap, float width)
    {
        var style = ImGui.GetStyle();
        var spacing = gap.HasValue ? new Vector2(gap.Value) : style.ItemSpacing;
        var hasContent = false;
        foreach (ref var item in items)
        {
            if (item.Kind == ItemKind.Spacer)
                continue;

            hasContent = true;
            item.Width = item.Kind switch
            {
                ItemKind.Button => item.Action.Button.Measure(style.FramePadding.X),
                ItemKind.Editor => MathF.Ceiling(ImGui.GetFrameHeight() * MinimumEditorFrameWidths),
                _ => ImGui.CalcTextSize(item.Label!).X,
            };
        }

        if (!hasContent)
            return;

        var horizontal = RowLayout.Arrange(items, width, spacing.X);
        using var group = ImGuiRaii.Group();
        using var unwrapped = ImGuiRaii.TextWrapPos(-1);
        using var itemSpacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing, spacing, enable: gap.HasValue);
        var first = true;
        foreach (ref var item in items)
        {
            if (!horizontal && item.Kind == ItemKind.Spacer)
                continue;

            if (horizontal && !first)
                ImGui.SameLine();
            first = false;
            switch (item.Kind)
            {
                case ItemKind.Spacer:
                    ImGui.Dummy(new Vector2(item.Width, 0));
                    break;
                case ItemKind.Text:
                    ImGui.AlignTextToFramePadding();
                    new Ui().Text(item.Label!, item.TextColor);
                    break;
                case ItemKind.Button:
                    item.Action.Activation = item.Action.Button.Submit(item.Width);
                    break;
                case ItemKind.Editor:
                    item.Edit = item.Editor.Submit(item.Label!, horizontal ? item.Width : MathF.Max(1, width));
                    break;
            }
        }
    }

    internal static void ValidateLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0)
            throw new ArgumentException("Expected a single line without embedded NUL.", nameof(label));
    }

    [UnscopedRef]
    private ref RowItem Append(RowItem item)
    {
        EnsureCollecting();
        if (_count == Capacity)
            throw new InvalidOperationException("Row capacity exceeded. Split the row.");

        ref var slot = ref _items[_count++];
        slot = item;
        return ref slot;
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

internal readonly ref struct ItemSlot<T>
{
    private readonly ref readonly RowState _state;
    private readonly ref T _item;

    internal ItemSlot(ref readonly RowState state, ref T item)
    {
        _state = ref state;
        _item = ref item;
    }

    internal ref T Configuration
    {
        get
        {
            if (Unsafe.IsNullRef(in _state) || _state != RowState.Collecting)
                throw new InvalidOperationException("Only a collecting row can be configured.");
            return ref _item;
        }
    }

    internal ref readonly T Result
    {
        get
        {
            if (Unsafe.IsNullRef(in _state) || _state != RowState.Complete)
                throw new InvalidOperationException("Call Draw before reading row results.");
            return ref _item;
        }
    }
}
