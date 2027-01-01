namespace TedToolkit.Hexa.UI;

/// <summary>Placement of a row's items within unused horizontal space.</summary>
public enum Alignment
{
    /// <summary>Keep the group at the left edge.</summary>
    Start,
    /// <summary>Center the group.</summary>
    Center,
    /// <summary>Move the group to the right edge.</summary>
    End,
}

public readonly ref partial struct Layout
{
    // Opening a root never needs the parent item or its append machinery.
    internal static Layout Open(LayoutMode mode, Alignment alignment = default, int columns = 1)
    {
        ValidateOptions(columns, alignment);
        return WindowScope.Hidden ? default : new Layout(Create(mode, null, alignment, columns));
    }

    internal static Layout Open(LayoutMode mode, LayoutLease owner,
        int? key = null, int span = 1, Anchor anchor = default, Alignment alignment = default, int columns = 1)
    {
        ValidateOptions(columns, alignment);
        if (WindowScope.Hidden || owner.Data is null) return default;
        var parent = owner.Get(RowState.Collecting);
        parent.EnsureOpen();
        var data = Create(mode, parent, alignment, columns);
        data.ParentIndex = parent.Items.Count;
        new Layout(parent).Append(new RowItem
        {
            Kind = ItemKind.Container, Key = key ?? data.ParentIndex, Child = data,
        }, span, anchor);
        return new Layout(data);
    }

    private static void ValidateOptions(int columns, Alignment alignment)
    {
        if (columns < 1) throw new ArgumentOutOfRangeException(nameof(columns));
        if ((uint)alignment > (uint)Alignment.End) throw new ArgumentOutOfRangeException(nameof(alignment));
    }

    private static LayoutData Create(LayoutMode mode, LayoutData? parent, Alignment alignment, int columns)
    {
        var data = LayoutStorage.Rent(mode, parent);
        data.Columns = mode == LayoutMode.Grid ? columns : 0;
        data.MinWidth = 1;
        data.MaxColumns = int.MaxValue;
        data.Alignment = alignment;
        data.HorizontalGap = data.VerticalGap = null;
        return data;
    }

    private LayoutData Configure(LayoutMode? mode = null)
    {
        var data = _lease.Get(RowState.Collecting);
        if (mode.HasValue && data.Mode != mode)
            throw new InvalidOperationException("This option belongs to a different container.");
        if (data.Submitted != 0 || data.Parent is { } parent && parent.Submitted > data.ParentIndex)
            throw new InvalidOperationException("Configure the container before requesting an interaction.");
        return data;
    }

    /// <summary>Set both gaps on this scope.</summary>
    public Layout Gap(float pixels)
    {
        if (_lease.Data is null) return this;
        var data = Configure();
        data.HorizontalGap = data.VerticalGap = LayoutGap.Validate(pixels);
        return this;
    }

    /// <summary>Set horizontal spacing.</summary>
    public Layout HorizontalGap(float pixels)
    {
        if (_lease.Data is not null) Configure().HorizontalGap = LayoutGap.Validate(pixels);
        return this;
    }

    /// <summary>Set vertical spacing.</summary>
    public Layout VerticalGap(float pixels)
    {
        if (_lease.Data is not null) Configure().VerticalGap = LayoutGap.Validate(pixels);
        return this;
    }

    /// <summary>Place fixed-width row items inside the remaining space.</summary>
    public Layout Align(Alignment alignment)
    {
        if (!Enum.IsDefined(alignment)) throw new ArgumentOutOfRangeException(nameof(alignment));
        if (_lease.Data is not null) Configure(LayoutMode.Row).Alignment = alignment;
        return this;
    }

    /// <summary>Set the mount key within the parent.</summary>
    public Layout Key(int key)
    {
        if (_lease.Data is not null) Mount().Key = key;
        return this;
    }

    /// <summary>Occupy consecutive columns of the parent grid.</summary>
    public Layout Span(int columns)
    {
        if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        if (_lease.Data is not null) Mount(LayoutMode.Grid).Span = columns;
        return this;
    }

    /// <summary>Position this layer within its parent stack.</summary>
    public Layout Anchor(Anchor anchor)
    {
        if (!Enum.IsDefined(anchor)) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (_lease.Data is not null) Mount(LayoutMode.Stack).Anchor = anchor;
        return this;
    }

    private ref RowItem Mount(LayoutMode? mode = null)
    {
        var data = Configure();
        if (data.Parent is not { } parent || mode.HasValue && parent.Mode != mode)
            throw new InvalidOperationException("This option requires a matching parent layout.");
        return ref parent.Span[data.ParentIndex];
    }

    /// <summary>Use a fixed number of equal columns.</summary>
    public Layout Columns(int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (_lease.Data is null) return this;
        var data = Configure(LayoutMode.Grid);
        data.PrefixWeights.Clear();
        data.Columns = count;
        return this;
    }

    /// <summary>Copy relative widths immediately, including stack-allocated input.</summary>
    public Layout Weights(scoped ReadOnlySpan<int> weights)
    {
        if (weights.IsEmpty) throw new ArgumentOutOfRangeException(nameof(weights));
        foreach (var weight in weights)
            if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weights));
        if (_lease.Data is null) return this;
        var data = Configure(LayoutMode.Grid);
        data.Columns = weights.Length;
        data.PrefixWeights.Clear();
        long total = 0;
        foreach (var weight in weights)
            data.PrefixWeights.Add(total += weight);
        return this;
    }

    /// <summary>Fit as many columns as the minimum width allows.</summary>
    public Layout MinWidth(float pixels)
    {
        if (!float.IsFinite(pixels) || pixels < 1) throw new ArgumentOutOfRangeException(nameof(pixels));
        if (_lease.Data is null) return this;
        var data = Configure(LayoutMode.Grid);
        data.Columns = 0;
        data.PrefixWeights.Clear();
        data.MinWidth = pixels;
        return this;
    }

    /// <summary>Limit the responsive column count.</summary>
    public Layout MaxColumns(int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (_lease.Data is not null) Configure(LayoutMode.Grid).MaxColumns = count;
        return this;
    }
}
