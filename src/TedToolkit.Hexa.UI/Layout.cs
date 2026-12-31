using System.Numerics;
using System.Runtime.InteropServices;
using LayerAnchor = TedToolkit.Hexa.UI.Anchor;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>A reusable view. Construct once and keep application state on the view.</summary>
public abstract class Component
{
    internal readonly int Identity = LayoutComponent.NextIdentity();

    /// <summary>Returns preferred size without submitting items or mutating state.</summary>
    public abstract Vector2 Measure(float availableWidth);

    /// <summary>Submits this view once at the current cursor within the assigned size.</summary>
    public abstract void Draw(Vector2 size);
}

/// <summary>Position of a stack layer within the largest child extent.</summary>
public enum Anchor
{
    /// <summary>Align to the top left.</summary>
    TopLeft,
    /// <summary>Center at the top.</summary>
    Top,
    /// <summary>Align to the top right.</summary>
    TopRight,
    /// <summary>Center on the left.</summary>
    Left,
    /// <summary>Center on both axes.</summary>
    Center,
    /// <summary>Center on the right.</summary>
    Right,
    /// <summary>Align to the bottom left.</summary>
    BottomLeft,
    /// <summary>Center at the bottom.</summary>
    Bottom,
    /// <summary>Align to the bottom right.</summary>
    BottomRight,
}

internal enum LayoutMode { Wrap, Grid, Stack, Column, Row }

/// <summary>One frame's container. Only the root submits the tree.</summary>
public readonly ref partial struct Layout
{
    private readonly LayoutLease _lease;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Layout(LayoutData data) => _lease = new(data, data.Generation);

    /// <summary>Configure a row in the current scope.</summary>
    public Layout Row() => Layout.Open(LayoutMode.Row, _lease);

    /// <summary>Configure row alignment. Equivalent to Row().Align(alignment).</summary>
    public Layout Row(Alignment alignment) => Layout.Open(LayoutMode.Row, _lease, alignment: alignment);

    /// <summary>Configure a grid in the current scope.</summary>
    public Layout Grid() => Layout.Open(LayoutMode.Grid, _lease);

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public Layout Grid(int columns) => Layout.Open(LayoutMode.Grid, _lease, columns: columns);

    /// <summary>Configure a wrap in the current scope.</summary>
    public Layout Wrap() => Layout.Open(LayoutMode.Wrap, _lease);

    /// <summary>Configure a stack in the current scope.</summary>
    public Layout Stack() => Layout.Open(LayoutMode.Stack, _lease);

    /// <summary>Configure a column in the current scope.</summary>
    public Layout Column() => Layout.Open(LayoutMode.Column, _lease);

    /// <summary>Advance to a measured cell with no separate submission step.</summary>
    public Layout Cell(int span = 1, Anchor anchor = default, int? key = null) =>
        Open(LayoutMode.Column, _lease, key, span, anchor);

    /// <summary>Paint this container with a reusable padded background.</summary>
    public Layout Surface(LayoutSurface surface)
    {
        if (_lease.Data is null) return this;
        ArgumentNullException.ThrowIfNull(surface);
        Configure().Surface = surface;
        return this;
    }

    /// <summary>Compose a view using its own identity or an optional stable mount key.</summary>
    public void Add(LayoutComponent component, int? key = null, int span = 1, Anchor anchor = default)
    {
        if (_lease.Data is null) return;
        ArgumentNullException.ThrowIfNull(component);
        var parent = _lease.Get(RowState.Collecting);
        var id = key ?? component.Identity;
        var automatic = !key.HasValue;
        if (!(parent.Mounts ??= []).Add((automatic, id)))
            throw new InvalidOperationException("Use a distinct key for each additional mount of the same component.");
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var child = Cell(span, anchor, id);
        parent.Span[^1].Automatic = automatic;
        child._lease.Data.Owner = component;
        parent.Root.HasComponents = true;
        component.Compose(child);
    }

    /// <summary>Queues a measured native component using its instance identity.</summary>
    public void Add(Component view, int span = 1, Anchor anchor = default)
    {
        ArgumentNullException.ThrowIfNull(view);
        Append(new RowItem { Kind = ItemKind.Component, Key = view.Identity, Automatic = true, View = view }, span, anchor);
    }

    /// <summary>Queues a custom view with explicit measurement and a stable scoped ID.</summary>
    public void Add(int key, Component view, int span = 1, Anchor anchor = default)
    {
        ArgumentNullException.ThrowIfNull(view);
        Append(new RowItem { Kind = ItemKind.Component, Key = key, View = view }, span, anchor);
    }

    /// <summary>Queues a single-line, pointer-transparent label.</summary>
    public Layout Text(string text, int span = 1, Anchor anchor = default, Vector4? color = null, float fontSize = 0)
    {
        ValidateLabel(text);
        if (!float.IsFinite(fontSize) || fontSize < 0)
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        Append(new RowItem { Kind = ItemKind.Text, Label = text, TextColor = color, FontSize = fontSize }, span, anchor);
        return this;
    }

    /// <summary>Updates a persistent checkbox value during root submission.</summary>
    public LayoutCheckBox CheckBox(string label, UiState<bool> state, int span = 1, Anchor anchor = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ValidateLabel(label);
        return new(Append(new RowItem { Kind = ItemKind.CheckBox, Label = label, Binding = state }, span, anchor));
    }

    /// <summary>Queues a checkbox snapshot. Read Value or Changed after the root draws.</summary>
    public LayoutCheckBox CheckBox(string label, bool value, int span = 1, Anchor anchor = default)
    {
        ValidateLabel(label);
        return new(Append(new RowItem { Kind = ItemKind.CheckBox, Label = label, Checked = value }, span, anchor));
    }

    /// <summary>Queues a native button. Read its result after the root draws.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RowButton Button(string label, int span = 1, Anchor anchor = default, float minWidth = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        ValidateLabel(label);
        if (!float.IsFinite(minWidth) || minWidth < 0)
            throw new ArgumentOutOfRangeException(nameof(minWidth));
        if (_lease.Data is null) return default;
        var data = PrepareAppend(span, anchor);
        data.HasLabels = true;
#if NET8_0_OR_GREATER
        // Reset clears every reference-containing slot. Newly grown arrays are
        // zero initialized too. Expose that slot without copying a blank RowItem.
        CollectionsMarshal.SetCount(data.Items, data.Items.Count + 1);
#else
        data.Items.Add(default);
#endif
        ref var item = ref data.Span[^1];
        item.Kind = ItemKind.Button;
        item.Span = span;
        item.Anchor = anchor;
        item.Action.Button.Label = label;
        item.Width = minWidth;
        return new(new ItemSlot(_lease, data.Items.Count - 1));
    }

    internal ItemSlot Append(RowItem item, int span, Anchor anchor)
    {
        if (_lease.Data is null) return default;
        var data = PrepareAppend(span, anchor);
        item.Span = span;
        item.Anchor = anchor;
        data.HasNonButton = true;
        data.HasLabels |= item.Kind is ItemKind.Text or ItemKind.CheckBox;
        data.Items.Add(item);
        return new ItemSlot(_lease, data.Items.Count - 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private LayoutData PrepareAppend(int span, Anchor anchor)
    {
        var data = _lease.Get(RowState.Collecting);
        if (span < 1 || (span != 1 && data.Mode != LayoutMode.Grid))
            throw new ArgumentOutOfRangeException(nameof(span));
        if (anchor != default && (data.Mode != LayoutMode.Stack || !Enum.IsDefined(anchor)))
            throw new ArgumentOutOfRangeException(nameof(anchor));
        // A result request only revisits ancestors of newly appended controls.
        for (var node = data; node != null && !node.Pending; node = node.Parent)
        {
            node.EnsureOpen();
            node.Pending = true;
        }
        return data;
    }

    /// <summary>Index of a directly activated button among this container's children.</summary>
    public int? ClickedIndex => _lease.Data is null ? null : _lease.Get(RowState.Complete).ClickedIndex;

    internal static float AvailableWidth(float? width)
    {
        if (width is { } value && (!float.IsFinite(value) || value < 1))
            throw new ArgumentOutOfRangeException(nameof(width));
        return MathF.Max(1, MathF.Floor(width ?? ImGui.GetContentRegionAvail().X));
    }

    /// <summary>Discard any pending controls. Earlier native interactions remain effective.</summary>
    public void Cancel()
    {
        if (_lease.Data is null) return;
        var root = _lease.Get(RowState.Collecting).Root;
        root.State = RowState.Cancelled;
        root.Callbacks?.Clear();
    }

    /// <summary>Close a child declaration or submit the remaining controls once.</summary>
    public void Dispose()
    {
        if (_lease.Data is null) return;
        var data = _lease.Current();
        if (data.Root.State != RowState.Collecting)
            return;
        if (data != data.Root)
            data.State = RowState.Closed;
        else
            SubmitRoot(data, null);
    }

    /// <summary>Measure and submit once, then dispatch registered actions.</summary>
    public Vector2 Submit(float? width = null)
    {
        if (_lease.Data is null) return default;
        return SubmitRoot(GetRoot(), width);
    }

    private static Vector2 SubmitRoot(LayoutData root, float? width)
    {
        if (root.EditCount != 0)
            throw new InvalidOperationException("Pass every bound edit to the root Submit call.");
        var size = Present(root, width);
        root.State = RowState.Complete;
        Dispatch(root);
        return size;
    }

    private LayoutData GetRoot()
    {
        var data = _lease.Get(RowState.Collecting);
        if (data != data.Root)
            throw new InvalidOperationException("Only the root layout can draw.");
        return data;
    }

    private static void Dispatch(LayoutData root)
    {
        LayoutCallback.Dispatch(root.Callbacks);
        if (root.HasComponents)
            Notify(root);
    }

    internal static void Notify(LayoutData data)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (ref readonly var item in data.Span)
            if (item.Child is { } child)
                Notify(child);
        data.Owner?.OnDrawn(new Layout(data));
    }

    internal static Vector2 Arrange(LayoutData data, float width)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var items = data.Span[data.Submitted..];
        if (data.Submitted == 0 && items.IsEmpty)
            return Vector2.Zero;
        var inset = data.Surface?.Padding ?? Vector2.Zero;
        if (!float.IsFinite(inset.X) || !float.IsFinite(inset.Y) || inset.X < 0 || inset.Y < 0)
            throw new InvalidOperationException("Invalid surface padding.");
        inset.X = Math.Min(inset.X, MathF.Floor((width - 1) / 2));
        width -= 2 * inset.X;
        var style = ImGui.GetStyle();
        var gap = style.ItemSpacing;
        gap.X = data.HorizontalGap ?? gap.X;
        gap.Y = data.VerticalGap ?? gap.Y;
        if (data.ResumeChild)
            GrowChild(data, width, gap);
        if (items.IsEmpty)
            return data.Extent;
        if (data.HasLabels) data.Measurements.Prepare(data, LayoutStorage.ActiveContext);
        if (data.Mode == LayoutMode.Row)
        {
            var rowSize = RowLayout.Place(data, items, width, gap, style);
            if (inset != Vector2.Zero)
            {
                foreach (ref var item in items)
                    item.Position += inset;
                rowSize += 2 * inset;
            }
            return data.Extent = rowSize;
        }
        var columns = data.Columns;
        if (data.Mode == LayoutMode.Grid)
        {
            if (columns == 0)
                columns = Math.Clamp((int)((width + gap.X) / (data.MinWidth + gap.X)), 1, data.MaxColumns);
            // Reserve at least one pixel per cell even in a nearly collapsed pane.
            columns = Math.Min(columns, (int)width);
            if (columns > 1)
                gap.X = Math.Min(gap.X, MathF.Floor((width - columns) / (columns - 1)));
        }
        var remaining = width - gap.X * (columns - 1) - columns;
        var weightSum = data.PrefixWeights.Count == 0 ? columns : data.PrefixWeights[columns - 1];
        var column = data.Column;
        var cursor = data.Cursor;
        var extent = data.Extent;
        for (var i = 0; i < items.Length; i++)
        {
            var index = data.Submitted + i;
            ref var item = ref items[i];
            var limit = width;
            if (data.Mode == LayoutMode.Grid)
            {
                var span = Math.Min(columns, item.Span);
                if (span > columns - column)
                {
                    column = 0;
                    cursor.Y = extent.Y + gap.Y;
                }
                cursor.X = Boundary(data, column, remaining, gap.X, weightSum);
                column += span;
                limit = Boundary(data, column, remaining, gap.X, weightSum) - gap.X - cursor.X;
            }

            var preferred = item.Kind switch
            {
                ItemKind.Container => Arrange(item.Child!, limit),
                ItemKind.Component => item.View!.Measure(limit),
                ItemKind.Editor or ItemKind.Slider => EditorSize(item.Label!, limit),
                ItemKind.Text => data.Measurements.Literal(index, in item),
                ItemKind.CheckBox => new Vector2(ImGui.GetFrameHeight() + style.ItemInnerSpacing.X +
                    data.Measurements.Measure(index, item.Label!, true).X, ImGui.GetFrameHeight()),
                _ => new Vector2(data.Measurements.ButtonWidth(index, in item, style.FramePadding.X), ImGui.GetFrameHeight()),
            };
            if (!float.IsFinite(preferred.X) || !float.IsFinite(preferred.Y) || preferred.X < 0 || preferred.Y < 0)
                throw new InvalidOperationException("Invalid component size.");
            if (item.Kind == ItemKind.Container && preferred == Vector2.Zero)
                continue;
            if (item.Kind == ItemKind.Text) item.Width = preferred.X;
            item.Size = new Vector2(data.Mode == LayoutMode.Grid ? limit : Math.Clamp(MathF.Ceiling(preferred.X), 1, limit),
                MathF.Max(1, MathF.Ceiling(preferred.Y)));
            if (data.Mode == LayoutMode.Wrap && cursor.X > 0 && cursor.X + item.Size.X > width)
                cursor = new Vector2(0, extent.Y + gap.Y);
            item.Position = cursor;
            extent = Vector2.Max(extent, cursor + item.Size);
            if (data.Mode == LayoutMode.Wrap)
                cursor.X += item.Size.X + gap.X;
            if (data.Mode == LayoutMode.Column)
                cursor.Y = extent.Y + gap.Y;
        }
        if (data.Mode == LayoutMode.Grid)
            extent.X = width;
        if (data.Mode == LayoutMode.Stack)
        {
            foreach (ref var item in items)
                item.Position = Position(extent, item.Size, item.Anchor);
        }
        if (inset != Vector2.Zero)
        {
            foreach (ref var item in items)
                item.Position += inset;
            extent += 2 * inset;
        }
        data.Column = column;
        data.Cursor = cursor;
        return data.Extent = extent;
    }

    internal static Vector2 Position(Vector2 extent, Vector2 size, Anchor anchor)
    {
        var space = extent - size;
        var center = new Vector2(MathF.Floor(space.X / 2), MathF.Floor(space.Y / 2));
        return anchor switch
        {
            LayerAnchor.Top => new(center.X, 0),
            LayerAnchor.TopRight => new(space.X, 0),
            LayerAnchor.Left => new(0, center.Y),
            LayerAnchor.Center => center,
            LayerAnchor.Right => new(space.X, center.Y),
            LayerAnchor.BottomLeft => new(0, space.Y),
            LayerAnchor.Bottom => new(center.X, space.Y),
            LayerAnchor.BottomRight => space,
            _ => Vector2.Zero,
        };
    }

    private static float Boundary(LayoutData data, int column, float width, float gap, long total)
    {
        var before = column == 0 || data.PrefixWeights.Count == 0 ? column : data.PrefixWeights[column - 1];
        return (float)Math.Round((double)width * before / total) + (gap + 1) * column;
    }

    private static void Submit(LayoutData data, Vector2 size, Vector2 origin)
    {
        data.Pending = false;
        if (size == Vector2.Zero)
        {
            data.Submitted = data.Items.Count;
            return;
        }
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var items = data.Span;
        data.Origin = origin;
        data.Surface?.Paint(origin, size);
        var mouse = data.Mode == LayoutMode.Stack ? ImGui.GetMousePos() - origin : default;
        var front = data.Mode == LayoutMode.Stack ? Hit(items, mouse) : -1;
        using var group = ImGuiRaii.Group();
        var startIndex = data.ResumeChild ? data.Submitted - 1 : data.Submitted;
        for (var index = startIndex; index < items.Length; index++)
        {
            ref var item = ref items[index];
            if (item.Size == Vector2.Zero || item.Kind == ItemKind.Spacer)
                continue;
            var start = origin + item.Position;
            ImGui.SetCursorScreenPos(start);
            // A full-width row button clips its own label. Keep parent clipping for
            // constrained buttons and overlapping layers.
            if (data.Mode == LayoutMode.Row && item.Kind == ItemKind.Button && item.Size.X >= item.Width)
            {
                using var buttonId = ImGuiRaii.ID(index);
                SubmitButton(data, index, ref item.Action, item.Size.X);
                continue;
            }
            using var clip = ImGuiRaii.ClipRect(start, start + item.Size, true);
            var covered = index < front && Contains(in item, mouse);
            using var blocked = new CoveredScope(covered);
            using var domain = ImGuiRaii.ID("##HexaView", enable: item.Automatic);
            using var id = ImGuiRaii.ID(item.Key ?? index);
            if (item.Child is { } child)
                Submit(child, item.Size, start);
            else if (item.View is { } view)
            {
                using var content = ImGuiRaii.Group();
                using var width = ImGuiRaii.ItemWidth(item.Size.X);
                view.Draw(item.Size);
            }
            else if (item.Kind == ItemKind.Text)
            {
                using var font = ImGuiRaii.Font(default, item.FontSize, enable: item.FontSize > 0);
                if (item.Width > item.Size.X)
                {
                    // A clip rectangle only affects rendering. TextUnformatted would
                    // still expand the native group to the full, unclipped width.
                    var color = item.TextColor is { } tint ? ImGui.GetColorU32(tint) : ImGui.GetColorU32(ImGuiCol.Text);
                    ImGui.GetWindowDrawList().AddText(start, color, item.Label!);
                    ImGui.Dummy(item.Size);
                }
                else
                {
                    using var unwrapped = ImGuiRaii.TextWrapPos(-1);
                    new Ui().Text(item.Label!, item.TextColor);
                }
            }
            else if (item.Inline)
            {
                item.Edit = item.Editor.Submit(item.Label!, item.Size.X);
                item.Changed = item.Edit.Changed;
            }
            else if (item.Kind is ItemKind.Editor or ItemKind.Slider)
                SubmitEditor(ref item);
            else if (item.Kind == ItemKind.CheckBox)
            {
                using var disabled = ImGuiRaii.Disabled(enable: item.Disabled);
                var state = item.Binding as UiState<bool>;
                item.Checked = state?.Value ?? item.Checked;
                item.Changed = ImGui.Checkbox(item.Label!, ref item.Checked);
                if (state is not null && item.Changed)
                    state.Value = item.Checked;
            }
            else
            {
                SubmitButton(data, index, ref item.Action, item.Size.X);
            }
        }
        data.Submitted = items.Length;
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(size);
    }

    private static void SubmitButton(LayoutData data, int index, ref ButtonData action, float width)
    {
        ref readonly var button = ref action.Button;
        var listen = action.Finished && button.Secondary is not null;
        bool right;
        if (!button.Running && button.Plain && !WindowScope.Hidden)
        {
            action.Clicked = data.Measurements.Button(index, button.Label, width);
            right = listen && ImGui.IsItemClicked(ImGuiMouseButton.Right);
        }
        else
        {
            action.Clicked = button.Activate(width, button.Running, listen, out right);
        }
        if (action.Clicked)
        {
            data.ClickedIndex = index;
            if (action.Finished && button.Primary is { } primary)
                LayoutCallback.Queue(data, index, primary, action.PrimaryOrder);
        }
        if (right) LayoutCallback.Queue(data, index, button.Secondary!, action.SecondaryOrder);
    }

    private static int Hit(ReadOnlySpan<RowItem> items, Vector2 mouse)
    {
        for (var index = items.Length - 1; index >= 0; index--)
        {
            ref readonly var item = ref items[index];
            if (item.Kind is not (ItemKind.Text or ItemKind.Spacer) && Contains(in item, mouse) &&
                (item.Child is null || Hit(item.Child.Span, mouse - item.Position) >= 0))
                return index;
        }
        return -1;
    }

    private static bool Contains(in RowItem item, Vector2 mouse)
    {
        var p = mouse - item.Position;
        return p.X >= 0 && p.Y >= 0 && p.X < item.Size.X && p.Y < item.Size.Y;
    }
}
