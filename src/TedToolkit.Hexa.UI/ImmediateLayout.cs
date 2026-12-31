using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>One screen-space layer in an immediate stack, declared back to front.</summary>
public readonly record struct StackLayer(Vector2 Size, Anchor Anchor = Anchor.TopLeft, bool Interactive = true);

public readonly ref partial struct Ui
{
    /// <summary>Use native cells for custom drawing with known geometry.</summary>
    public NativeLayouts Native => default;
}

/// <summary>Direct native groups for functions that submit ImGui items themselves.</summary>
public readonly struct NativeLayouts
{
    /// <summary>Configure an equal-column native table.</summary>
    public NativeGridBuilder Grid() => default;

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public NativeGridBuilder Grid(int columns) => Grid().Columns(columns);

    /// <summary>Group successive functions on one line using their native extents.</summary>
    public NativeRowBuilder Row() => default;

    /// <summary>Wrap at the content edge using known widths.</summary>
    public NativeWrapBuilder Wrap() => default;

    /// <summary>Configure a stack with known layers.</summary>
    public NativeStackBuilder Stack() => default;

    /// <summary>Group native items with scoped vertical spacing.</summary>
    public NativeColumnBuilder Column() => default;
}

/// <summary>Configure equal native cells.</summary>
public readonly struct NativeGridBuilder
{
    private int Count { get; init; }

    /// <summary>Set a positive number of columns.</summary>
    public NativeGridBuilder Columns(int count) => count > 0
        ? this with { Count = count } : throw new ArgumentOutOfRangeException(nameof(count));

    /// <summary>Enter the table. Check Succeed before using native cells.</summary>
    public ImmediateLayout Draw() => new(LayoutMode.Grid, columns: Math.Max(1, Count));
}

/// <summary>Configure a native row.</summary>
public readonly struct NativeRowBuilder
{
    private float? Spacing { get; init; }

    /// <summary>Set horizontal spacing in pixels.</summary>
    public NativeRowBuilder Gap(float pixels) => this with { Spacing = pixels };

    /// <summary>Enter the group.</summary>
    public ImmediateLayout Draw() => new(LayoutMode.Row, gap: Spacing);
}

/// <summary>Configure a native column.</summary>
public readonly struct NativeColumnBuilder
{
    private float? Spacing { get; init; }

    /// <summary>Set vertical spacing in pixels.</summary>
    public NativeColumnBuilder Gap(float pixels) => this with { Spacing = pixels };

    /// <summary>Enter the group.</summary>
    public ColumnScope Draw() => WindowScope.Hidden ? default : new(Spacing);
}

/// <summary>Configure native cells that wrap at the available width.</summary>
public readonly struct NativeWrapBuilder
{
    private float? Width { get; init; }
    private float? Spacing { get; init; }

    /// <summary>Set a common cell width in pixels.</summary>
    public NativeWrapBuilder CellWidth(float pixels) => this with { Width = pixels };

    /// <summary>Set the gap between cells.</summary>
    public NativeWrapBuilder Gap(float pixels) => this with { Spacing = pixels };

    /// <summary>Enter the group.</summary>
    public ImmediateLayout Draw() => new(LayoutMode.Wrap, cellWidth: Width, gap: Spacing);
}

/// <summary>Configure a native stack with explicit layer bounds.</summary>
public readonly ref struct NativeStackBuilder
{
    private ReadOnlySpan<StackLayer> Items { get; init; }

    /// <summary>Provide layer bounds from back to front, valid for the entire scope.</summary>
    public NativeStackBuilder Layers(ReadOnlySpan<StackLayer> layers) => this with { Items = layers };

    /// <summary>Enter the stack.</summary>
    public ImmediateLayout Draw() => !Items.IsEmpty ? new(LayoutMode.Stack, layers: Items)
        : throw new InvalidOperationException("Specify at least one layer before drawing a native stack.");
}

/// <summary>One using-local owns all child groups. Finish each cell before advancing. Do not copy.</summary>
public ref struct ImmediateLayout
{
    private readonly LayoutMode _mode;
    private readonly float? _cellWidth;
    private readonly float _available;
    private readonly Vector2 _gap;
    private readonly Vector2 _origin;
    private readonly ReadOnlySpan<StackLayer> _layers;
    private readonly Vector2 _extent;
    private readonly int _front;
    private readonly ImGuiRaii.IDDisposable0 _domain;
    private readonly ImGuiRaii.IDDisposable0 _scope;
    private readonly ImGuiRaii.TableDisposable0 _table;
    private readonly ImGuiRaii.GroupDisposable0 _outer;
    private ImGuiRaii.GroupDisposable0 _group;
    private ImGuiRaii.IDDisposable0 _cell;
    private ImGuiRaii.ClipRectDisposable0 _clip;
    private ImGuiRaii.ItemWidthDisposable0 _width;
    private CoveredScope _blocked;
    private Vector2 _cursor;
    private float _bottom;
    private int _index;
    private bool _disposed;

    internal ImmediateLayout(LayoutMode mode, int columns = 0, float? gap = null,
        float? cellWidth = null, ReadOnlySpan<StackLayer> layers = default)
    {
        if (WindowScope.Hidden) return;
        if (cellWidth.HasValue)
            Layout.AvailableWidth(cellWidth);
        _mode = mode;
        _cellWidth = cellWidth;
        _gap = LayoutGap.Validate(gap) is float spacing ? new Vector2(spacing) : ImGui.GetStyle().ItemSpacing;
        _available = Layout.AvailableWidth(null);
        _origin = ImGui.GetCursorScreenPos();
        _layers = layers;
        _extent = Vector2.Zero;
        _front = -1;
        if (mode == LayoutMode.Stack)
        {
            foreach (ref readonly var layer in layers)
            {
                var size = layer.Size;
                if (!float.IsFinite(size.X) || !float.IsFinite(size.Y) || size.X < 1 || size.Y < 1 || !Enum.IsDefined(layer.Anchor))
                    throw new ArgumentOutOfRangeException(nameof(layers));
                _extent = Vector2.Max(_extent, size);
            }
            for (var i = layers.Length - 1; i >= 0; i--)
            {
                ref readonly var layer = ref layers[i];
                var position = _origin + Layout.Position(_extent, layer.Size, layer.Anchor);
                if (layer.Interactive && ImGui.IsMouseHoveringRect(position, position + layer.Size))
                {
                    _front = i;
                    break;
                }
            }
        }
        var sequence = LayoutStorage.NextScope();
        _domain = ImGuiRaii.ID("##HexaCells");
        _scope = ImGuiRaii.ID(sequence);
        _outer = ImGuiRaii.Group(enable: mode != LayoutMode.Grid);
        _table = ImGuiRaii.Table("##grid", columns,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings, enable: mode == LayoutMode.Grid);
    }

    /// <summary>Whether the native container is open.</summary>
    public readonly bool Succeed => _domain.Succeed && !_disposed && (_mode != LayoutMode.Grid || _table.Succeed);

    /// <summary>Test a container before drawing.</summary>
    public static bool operator !(ImmediateLayout layout) => !layout.Succeed;

    /// <summary>Test a container before drawing.</summary>
    public static bool operator true(ImmediateLayout layout) => layout.Succeed;

    /// <summary>Test a container before drawing.</summary>
    public static bool operator false(ImmediateLayout layout) => !layout.Succeed;

    /// <summary>Advance and return the current immediate UI. A wrap cell needs a width known before submission.</summary>
    public Ui Cell(float? width = null, int? key = null)
    {
        if (WindowScope.Hidden) return Ui.Current;
        if (!Succeed)
            throw new InvalidOperationException("The immediate layout is not open.");
        if (_mode == LayoutMode.Stack && _index >= _layers.Length)
            throw new InvalidOperationException("Every stack cell needs a declared layer.");
        if (width.HasValue && _mode != LayoutMode.Wrap)
            throw new InvalidOperationException("Only wrap cells accept a width.");

        var limit = 0f;
        if (_mode == LayoutMode.Wrap)
        {
            var requested = width ?? _cellWidth ?? throw new InvalidOperationException("Supply a wrap cell width.");
            limit = Math.Min(_available, Layout.AvailableWidth(requested));
        }

        EndCell();
        switch (_mode)
        {
            case LayoutMode.Grid:
                // The native table sets column clipping even if the column is offscreen.
                ImGui.TableNextColumn();
                break;
            case LayoutMode.Row:
                if (_index > 0) ImGui.SameLine(0, _gap.X);
                break;
            case LayoutMode.Wrap:
                if (_cursor.X > 0 && _cursor.X + limit > _available)
                    _cursor = new Vector2(0, _bottom + _gap.Y);
                var start = _origin + _cursor;
                ImGui.SetCursorScreenPos(start);
                _clip = ImGuiRaii.ClipRect(start, new Vector2(start.X + limit, float.MaxValue), true);
                _cursor.X += limit + _gap.X;
                break;
            case LayoutMode.Stack:
                ref readonly var layer = ref _layers[_index];
                var position = _origin + Layout.Position(_extent, layer.Size, layer.Anchor);
                ImGui.SetCursorScreenPos(position);
                _clip = ImGuiRaii.ClipRect(position, position + layer.Size, true);
                var covered = _index < _front && ImGui.IsMouseHoveringRect(position, position + layer.Size);
                _blocked = new CoveredScope(!layer.Interactive || covered);
                limit = layer.Size.X;
                break;
        }

        _cell = ImGuiRaii.ID(key ?? _index);
        _width = ImGuiRaii.ItemWidth(limit, enable: limit > 0);
        _group = ImGuiRaii.Group();
        // Give each column the same baseline even when the previous one ended with a framed control.
        if (_mode == LayoutMode.Grid)
            ImGui.AlignTextToFramePadding();
        _index++;
        return new Ui();
    }

    /// <summary>Place one native checkbox in the next cell.</summary>
    public CheckBoxBuilder CheckBox(string label) => Next(label, ItemKind.CheckBox).CheckBox(label);

    /// <summary>Place one native checkbox and report its edit.</summary>
    public bool CheckBox(string label, ref bool value) => CheckBox(label).Changed(ref value);

    /// <summary>Place one native button in the next cell.</summary>
    public ButtonBuilder Button(string label) => Next(label, ItemKind.Button).Button(label);

    /// <summary>Place a literal caption in the next cell.</summary>
    public void Text(string text, Vector4? color = null) => Next(text, ItemKind.Text).Text(text, color);

    /// <summary>Place one numeric slider in the next cell.</summary>
    public SliderBuilder Slider(string label) => EditorCell(label).Slider(label);

    /// <summary>Place a text editor in the next cell.</summary>
    public TextInputBuilder TextInput(string label) => EditorCell(label).TextInput(label);

    private Ui EditorCell(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (WindowScope.Hidden) return Ui.Current;
        var ui = Cell();
        if (_mode != LayoutMode.Row)
        {
            var width = _mode switch
            {
                LayoutMode.Wrap => Math.Min(_cellWidth!.Value, _available),
                LayoutMode.Stack => _layers[_index - 1].Size.X,
                _ => ImGui.GetContentRegionAvail().X,
            };
            var caption = ImGui.CalcTextSize(label, true).X;
            if (caption > 0) width -= caption + ImGui.GetStyle().ItemInnerSpacing.X;
            ImGui.SetNextItemWidth(MathF.Max(1, width));
        }
        return ui;
    }

    private Ui Next(string label, ItemKind kind)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (_mode != LayoutMode.Wrap || _cellWidth.HasValue)
            return Cell();
        var style = ImGui.GetStyle();
        var width = ImGui.CalcTextSize(label, kind != ItemKind.Text).X;
        width += kind switch
        {
            ItemKind.CheckBox => ImGui.GetFrameHeight() + style.ItemInnerSpacing.X,
            ItemKind.Button => style.FramePadding.X * 2,
            _ => 0,
        };
        return Cell(MathF.Max(1, MathF.Ceiling(width)));
    }

    private void EndCell()
    {
        if (_index == 0) return;
        _group.Dispose();
        if (_mode == LayoutMode.Wrap)
            _bottom = Math.Max(_bottom, ImGui.GetItemRectMax().Y - _origin.Y);
        _width.Dispose();
        _cell.Dispose();
        _blocked.Dispose();
        _clip.Dispose();
    }

    /// <summary>Close the final cell and restore the parent's native scopes.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        EndCell();
        if (_mode == LayoutMode.Stack || (_mode == LayoutMode.Wrap && _index > 0))
        {
            ImGui.SetCursorScreenPos(_origin);
            ImGui.Dummy(_mode == LayoutMode.Stack ? _extent : new Vector2(_available, _bottom));
        }
        _table.Dispose();
        _outer.Dispose();
        _scope.Dispose();
        _domain.Dispose();
    }
}

// Preserve the host's alpha and allow the later layer to claim hover.
internal readonly ref struct CoveredScope
{
    private readonly ImGuiRaii.ItemFlagDisposable0 _overlap;
    private readonly ImGuiRaii.StyleVarDisposable1 _alpha;
    private readonly ImGuiRaii.DisabledDisposable0 _disabled;

    internal CoveredScope(bool covered)
    {
        if (!covered) return;
        _overlap = ImGuiRaii.ItemFlag((ImGuiItemFlags)ImGuiItemFlagsPrivate.AllowOverlap, true);
        _alpha = ImGuiRaii.StyleVar(ImGuiStyleVar.DisabledAlpha, 1f);
        _disabled = ImGuiRaii.Disabled();
    }

    public void Dispose()
    {
        _disabled.Dispose();
        _alpha.Dispose();
        _overlap.Dispose();
    }
}
