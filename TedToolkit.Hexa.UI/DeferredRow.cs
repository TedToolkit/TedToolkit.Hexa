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
    [UnscopedRef]
    public RowText Text(string text)
    {
        ValidateLabel(text);
        Append(new RowItem { Kind = ItemKind.Text, Label = text });
        return new RowText(new RowSlot(in _state, ref _items[_count - 1]));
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
        Append(new RowItem { Kind = ItemKind.Button, Button = new ButtonBuilder(label).Disabled(disabled) });
        return new RowButton(new RowSlot(in _state, ref _items[_count - 1]));
    }

    /// <summary>Queues a flexible single-line input with a hidden ## ID and a value snapshot.</summary>
    [UnscopedRef]
    public RowInput Edit(TextInputBuilder editor, string value)
    {
        editor.Validate(value, true);
        Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1 });
        return new RowInput(new RowSlot(in _state, ref _items[_count - 1]));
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
            item.Width = item.Kind switch
            {
                ItemKind.Button => item.Button.Measure(padding.X),
                ItemKind.Editor => MathF.Ceiling(ImGui.GetFrameHeight() * 3),
                _ => ImGui.CalcTextSize(item.Label!).X,
            };
        }

        if (!hasContent)
            return;

        var width = ImGui.GetContentRegionAvail().X;
        var horizontal = RowLayout.Arrange(items, width, gap);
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
                    new TextBuilder(item.Label!, item.Muted).Draw();
                    break;
                case ItemKind.Button:
                    item.Activation = item.Button.Submit(item.Width);
                    break;
                case ItemKind.Editor:
                    item.Edit = item.Editor.Submit(item.Label!, horizontal ? item.Width : MathF.Max(1, width));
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

internal readonly ref struct RowSlot
{
    private readonly ref readonly RowState _state;
    private readonly ref RowItem _item;

    internal RowSlot(ref readonly RowState state, ref RowItem item)
    {
        _state = ref state;
        _item = ref item;
    }

    internal ref RowItem Configuration
    {
        get
        {
            if (Unsafe.IsNullRef(in _state) || _state != RowState.Collecting)
                throw new InvalidOperationException("Only a collecting row can be configured.");
            return ref _item;
        }
    }

    internal ref readonly RowItem Result
    {
        get
        {
            if (Unsafe.IsNullRef(in _state) || _state != RowState.Complete)
                throw new InvalidOperationException("Call Draw before reading button results.");
            return ref _item;
        }
    }
}
