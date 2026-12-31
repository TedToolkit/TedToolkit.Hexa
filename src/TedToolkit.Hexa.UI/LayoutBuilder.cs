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

/// <summary>Immutable options for a row, column, wrap or stack. Draw opens the scope.</summary>
public readonly ref struct LayoutBuilder
{
    private readonly LayoutLease? _parent;
    private readonly LayoutMode _mode;
    private int? Identity { get; init; }
    private int Tracks { get; init; }
    private Anchor Position { get; init; }
    private float? Horizontal { get; init; }
    private float? Vertical { get; init; }
    private LayoutSurface? Background { get; init; }

    internal LayoutBuilder(LayoutMode mode, LayoutLease? parent = null, int? key = null,
        int span = 1, Anchor anchor = default)
    {
        _mode = mode;
        _parent = parent;
        Identity = key;
        Tracks = span;
        Position = anchor;
    }

    /// <summary>Set both gaps in pixels, or use the current style when omitted.</summary>
    public LayoutBuilder Gap(float pixels) => this with { Horizontal = pixels, Vertical = pixels };

    internal LayoutBuilder HorizontalGap(float pixels) => this with { Horizontal = pixels };
    internal LayoutBuilder VerticalGap(float pixels) => this with { Vertical = pixels };

    /// <summary>Keep this child stable when its siblings move.</summary>
    public LayoutBuilder Key(int key) => this with { Identity = key };

    /// <summary>Occupy consecutive columns in the parent grid.</summary>
    public LayoutBuilder Span(int columns) => this with { Tracks = columns };

    /// <summary>Position this layer in its parent stack.</summary>
    public LayoutBuilder Anchor(Anchor anchor) => this with { Position = anchor };

    /// <summary>Paint a reusable surface behind this container.</summary>
    public LayoutBuilder Surface(LayoutSurface surface) =>
        this with { Background = surface ?? throw new ArgumentNullException(nameof(surface)) };

    /// <summary>Enter this container. Closing the outermost scope submits the tree.</summary>
    public Layout Draw() => Open();

    internal Layout Open(int columns = 0, float minWidth = 1, int maxColumns = int.MaxValue,
        scoped ReadOnlySpan<int> weights = default, Alignment alignment = Alignment.Start)
    {
        if (WindowScope.Hidden) return default;
        LayoutData? parent = null;
        if (_parent is { } lease)
        {
            if (lease.Data is null) return default;
            parent = lease.Get(RowState.Collecting);
            parent.EnsureOpen();
        }
        else if (Tracks != 1 || Position != default || Identity.HasValue)
            throw new InvalidOperationException("Key, Span and Anchor require a parent layout.");

        var horizontal = LayoutGap.Validate(Horizontal);
        var vertical = LayoutGap.Validate(Vertical);
        var data = LayoutStorage.Rent(_mode, parent);
        data.HorizontalGap = horizontal;
        data.VerticalGap = vertical;
        data.Surface = Background;
        data.Alignment = alignment;
        data.Columns = columns;
        data.MinWidth = minWidth;
        data.MaxColumns = maxColumns;
        long total = 0;
        foreach (var weight in weights)
        {
            if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weights));
            total += weight;
            data.PrefixWeights.Add(total);
        }
        if (parent is not null)
            new Layout(parent).Append(new RowItem
            {
                Kind = ItemKind.Container, Key = Identity ?? parent.Items.Count, Child = data,
            }, Tracks, Position);
        return new Layout(data);
    }
}

/// <summary>Configure equal, responsive or weighted tracks before opening a grid.</summary>
public readonly ref struct GridBuilder
{
    private LayoutBuilder Layout { get; init; }
    private int Count { get; init; }
    private float Minimum { get; init; }
    private int Limit { get; init; }
    private ReadOnlySpan<int> Ratios { get; init; }

    internal GridBuilder(LayoutBuilder layout)
    {
        Layout = layout;
        Count = 1;
        Minimum = 1;
        Limit = int.MaxValue;
    }

    /// <summary>Use a fixed number of equal columns.</summary>
    public GridBuilder Columns(int count) => count > 0
        ? this with { Count = count, Ratios = default }
        : throw new ArgumentOutOfRangeException(nameof(count));

    /// <summary>Use positive relative column widths. Draw consumes the span immediately.</summary>
    public GridBuilder Weights(ReadOnlySpan<int> weights) => !weights.IsEmpty
        ? this with { Count = weights.Length, Ratios = weights }
        : throw new ArgumentOutOfRangeException(nameof(weights));

    /// <summary>Fit as many equal columns as the minimum width allows.</summary>
    public GridBuilder MinWidth(float pixels) => float.IsFinite(pixels) && pixels >= 1
        ? this with { Minimum = pixels, Count = 0, Ratios = default }
        : throw new ArgumentOutOfRangeException(nameof(pixels));

    /// <summary>Limit the number of responsive columns.</summary>
    public GridBuilder MaxColumns(int count) => count > 0
        ? this with { Limit = count }
        : throw new ArgumentOutOfRangeException(nameof(count));

    /// <summary>Set both gaps in pixels.</summary>
    public GridBuilder Gap(float pixels) => this with { Layout = Layout.Gap(pixels) };

    /// <summary>Set the gap between columns.</summary>
    public GridBuilder HorizontalGap(float pixels) => this with { Layout = Layout.HorizontalGap(pixels) };

    /// <summary>Set the gap between rows.</summary>
    public GridBuilder VerticalGap(float pixels) => this with { Layout = Layout.VerticalGap(pixels) };

    /// <inheritdoc cref="LayoutBuilder.Key"/>
    public GridBuilder Key(int key) => this with { Layout = Layout.Key(key) };

    /// <inheritdoc cref="LayoutBuilder.Span"/>
    public GridBuilder Span(int columns) => this with { Layout = Layout.Span(columns) };

    /// <inheritdoc cref="LayoutBuilder.Anchor"/>
    public GridBuilder Anchor(Anchor anchor) => this with { Layout = Layout.Anchor(anchor) };

    /// <summary>Enter the grid. The default is one column.</summary>
    public Layout Draw() => Layout.Open(Count, Minimum, Limit, Ratios);
}

/// <summary>Configure a row. Flexible spacers take priority over group alignment.</summary>
public readonly ref struct RowBuilder
{
    private LayoutBuilder Layout { get; init; }
    private Alignment Alignment { get; init; }

    internal RowBuilder(LayoutBuilder layout) => Layout = layout;

    /// <inheritdoc cref="LayoutBuilder.Gap"/>
    public RowBuilder Gap(float pixels) => this with { Layout = Layout.Gap(pixels) };

    /// <summary>Place a group of fixed-width items within the available row.</summary>
    public RowBuilder Align(Alignment alignment) => Enum.IsDefined(alignment)
        ? this with { Alignment = alignment } : throw new ArgumentOutOfRangeException(nameof(alignment));

    /// <inheritdoc cref="LayoutBuilder.Key"/>
    public RowBuilder Key(int key) => this with { Layout = Layout.Key(key) };

    /// <inheritdoc cref="LayoutBuilder.Span"/>
    public RowBuilder Span(int columns) => this with { Layout = Layout.Span(columns) };

    /// <inheritdoc cref="LayoutBuilder.Anchor"/>
    public RowBuilder Anchor(Anchor anchor) => this with { Layout = Layout.Anchor(anchor) };

    /// <summary>Enter the row.</summary>
    public Layout Draw() => Layout.Open(alignment: Alignment);
}
