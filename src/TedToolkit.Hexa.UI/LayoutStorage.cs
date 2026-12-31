using System.Numerics;
using System.Runtime.InteropServices;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI;

/// <summary>Reusable layout storage on the current rendering thread.</summary>
public static class LayoutStorage
{
    [ThreadStatic] private static Frame? _current;

    /// <summary>Optionally reserve a minimum number of lists and slots before the first frame.</summary>
    public static void Reserve(int containers, int itemsPerContainer)
    {
        if (containers < 0) throw new ArgumentOutOfRangeException(nameof(containers));
        if (itemsPerContainer < 0) throw new ArgumentOutOfRangeException(nameof(itemsPerContainer));
        var frame = _current ??= new();
        frame.Scopes.EnsureCapacity(containers);
        frame.Responses.EnsureCapacity(itemsPerContainer);
        for (var i = 0; i < containers; i++)
        {
            var data = frame.At(i);
            data.Items.EnsureCapacity(itemsPerContainer);
            data.Measurements.Reserve(itemsPerContainer);
            data.PrefixWeights.EnsureCapacity(itemsPerContainer);
        }
    }

    /// <summary>Call after mutating the current font's glyph metrics or remaps in place.</summary>
    public static void InvalidateTextMeasurements() => _current?.ClearMeasurements();

    /// <summary>Release the thread's retained capacity after the last draw, for example at shutdown.</summary>
    public static void Release()
    {
        _current?.Reset();
        _current = null;
    }

    private static Frame CurrentFrame()
    {
        var frame = _current ??= new();
        var context = ImGui.GetCurrentContext();
        if (context.IsNull)
            throw new InvalidOperationException("Create an ImGui context before declaring a layout.");
        var number = ImGui.GetFrameCount();
        if (frame.Context != context || frame.Number != number)
        {
            if (frame.Context != context) frame.ClearMeasurements();
            frame.Reset();
            frame.Context = context;
            frame.Number = number;
        }
        return frame;
    }

    // Counters are local to the current window and ID stack. Nested groups
    // cannot renumber a later sibling of their parent.
    internal static int NextScope() => NextScope(CurrentFrame());

    // Present has just validated the root lease and cannot change frames here.
    internal static int NextLayoutScope() => NextScope(_current!);

    private static int NextScope(Frame frame)
    {
        var parent = ImGui.GetID("##HexaCells");
        return CollectionsMarshal.GetValueRefOrAddDefault(frame.Scopes, parent, out _)++;
    }

    internal static LayoutData Rent(LayoutMode mode, LayoutData? parent)
    {
        var frame = CurrentFrame();
        var data = frame.At(frame.Used++);
        data.Mode = mode;
        data.Parent = parent;
        data.Root = parent?.Root ?? data;
        return data;
    }

    internal static bool InFrame => _current is { } frame &&
        frame.Context == ImGui.GetCurrentContext() && !frame.Context.IsNull && frame.Number == ImGui.GetFrameCount();

    // Only explicitly requested responses occupy slots. Indices survive list growth.
    internal static List<ButtonResponse> Responses => _current!.Responses;

    private sealed class Frame
    {
        private readonly List<LayoutData> _containers = [];
        internal readonly List<ButtonResponse> Responses = [];
        internal readonly Dictionary<uint, int> Scopes = [];
        internal ImGuiContextPtr Context;
        internal int Number;
        internal int Used;

        internal LayoutData At(int index)
        {
            if (index == _containers.Count)
                _containers.Add(new LayoutData());
            return _containers[index];
        }

        internal void ClearMeasurements()
        {
            foreach (var data in _containers) data.Measurements.Clear();
        }

        internal void Reset()
        {
            for (var i = 0; i < Used; i++)
                _containers[i].Reset();
            Used = 0;
            Scopes.Clear();
            Responses.Clear();
        }
    }
}

internal sealed class LayoutData
{
    internal readonly List<RowItem> Items = [];
    internal TextMeasurements Measurements;
    internal bool HasLabels, HasNonButton;
    internal readonly List<long> PrefixWeights = [];
    internal LayoutData Root = null!;
    internal LayoutComponent? Owner;
    internal LayoutSurface? Surface;
    internal HashSet<(bool Automatic, int Id)>? Mounts;
    internal bool HasComponents;
    internal LayoutData? Parent;
    internal int Submitted;
    internal Vector2 Origin, Extent, Cursor;
    internal int Column, Scope;
    internal float Width;
    internal float? ActionLeft;
    internal List<LayoutCallback>? Callbacks;
    internal bool OpenPath;
    internal bool Pending;
    internal bool ResumeChild => Submitted > 0 && Span[Submitted - 1].Child is { Pending: true };
    internal int EditCount;
    internal int ValidationPass;
    internal long Generation;
    internal RowState State;
    internal LayoutMode Mode;
    internal Alignment Alignment;
    internal float? HorizontalGap, VerticalGap;
    internal int MaxColumns;
    internal float MinWidth;
    internal int Columns;
    internal int? ClickedIndex;

    internal void EnsureOpen()
    {
        if (Submitted > 0 && (!OpenPath || Parent is { } parent && parent.Span[^1].Child != this))
            throw new InvalidOperationException("This group has its final bounds. Declare all layers and surfaces before asking for results.");
    }

    internal Span<RowItem> Span => CollectionsMarshal.AsSpan(Items);

    internal void Reset()
    {
        Generation++;
        Items.Clear();
        PrefixWeights.Clear();
        Owner = null;
        Surface = null;
        Mounts?.Clear();
        Parent = null;
        Submitted = Column = 0;
        Origin = Extent = Cursor = default;
        Width = 0;
        ActionLeft = null;
        Callbacks?.Clear();
        OpenPath = Pending = false;
        HasComponents = HasLabels = HasNonButton = false;
        EditCount = ValidationPass = 0;
        Root = null!;
        State = RowState.Collecting;
        ClickedIndex = null;
    }
}

internal readonly record struct LayoutLease(LayoutData Data, long Generation)
{
    internal LayoutData Current()
    {
        if (Data is null || Data.Generation != Generation || !LayoutStorage.InFrame)
            throw new InvalidOperationException("Layout handle is outside its frame.");
        return Data;
    }

    internal LayoutData Get(RowState expected)
    {
        var data = Current();
        if (data.Root.State != expected || expected == RowState.Collecting && data.State == RowState.Closed)
            throw new InvalidOperationException(expected == RowState.Complete
                ? "Close the root scope before reading results." : "The layout is no longer open.");
        return Data;
    }
}

internal enum RowState : byte { Collecting, Closed, Drawing, Complete, Cancelled }

internal readonly ref struct ItemSlot(LayoutLease lease, int index)
{
    private static readonly RowItem Empty = default;
    internal Layout Parent => Skipped ? default : new(lease.Get(RowState.Collecting));
    internal bool Skipped => lease.Data is null;

    internal void Register()
    {
        if (!Skipped) lease.Get(RowState.Collecting).Root.EditCount++;
    }

    internal Layout OnClick(Action action) =>
        Register(action, null, null, static c => ((Action)c.Handler)());

    internal Layout OnClick<TState>(TState state, Action<TState> action) where TState : class =>
        Register(action, state, null, static c => ((Action<TState>)c.Handler)((TState)c.State!));

    internal void OnChange<T>(Action<T> action, ReadValue<T> read) =>
        Register(action, null, read, static c => ((Action<T>)c.Handler)(c.Value<T>()));

    internal void OnChange<TState, T>(TState state, Action<TState, T> action, ReadValue<T> read)
        where TState : class =>
        Register(action, state, read, static c => ((Action<TState, T>)c.Handler)((TState)c.State!, c.Value<T>()));

    private Layout Register(Delegate handler, object? state, Delegate? reader, Action<LayoutCallback> invoke)
    {
        if (Skipped) return default;
        ArgumentNullException.ThrowIfNull(handler);
        ref var item = ref Configuration;
        if (item.HasCallback)
            throw new InvalidOperationException("A control can have only one callback.");
        item.HasCallback = true;
        var owner = lease.Data;
        (owner.Root.Callbacks ??= []).Add(new(owner, index, handler, state, reader, invoke));
        return new Layout(owner);
    }

    internal void Validate(LayoutData root)
    {
        var data = lease.Current();
        if (data.Root != root)
            throw new InvalidOperationException("The edit belongs to another root.");
        ref var item = ref data.Span[index];
        if (item.ValidationPass == root.ValidationPass)
            throw new InvalidOperationException("Each edit must appear exactly once.");
        item.ValidationPass = root.ValidationPass;
    }

    internal ref RowItem Configuration
    {
        get
        {
            var data = lease.Get(RowState.Collecting);
            if (index < data.Submitted)
                throw new InvalidOperationException("This control has already been submitted.");
            return ref data.Span[index];
        }
    }

    internal ref readonly RowItem Result => ref Read(false);

    internal ref readonly RowItem ReadNow() => ref Read(true);

    internal bool Changed<T>(ref T value, ReadValue<T> read)
    {
        if (Skipped) return false;
        ref readonly var item = ref ReadNow();
        value = read(in item);
        return item.Changed;
    }

    internal Vector2 Bounds(bool maximum)
    {
        if (Skipped) return default;
        ref readonly var item = ref Result;
        var min = lease.Data.Origin + item.Position;
        return maximum ? min + item.Size : min;
    }

    internal ButtonResponse Response(bool submit)
    {
        if (Skipped) return default;
        ref readonly var action = ref Read(submit, capture: submit).Action;
        if (!action.Capture)
            throw new InvalidOperationException("The button was already drawn. Use CaptureResponse() before submission to read it later.");
        return LayoutStorage.Responses[action.ResponseIndex];
    }

    private ref readonly RowItem Read(bool request, bool capture = false)
    {
        if (Skipped) return ref Empty;
        var data = lease.Current();
        if (request && data.Root.State == RowState.Collecting && index >= data.Submitted)
        {
            if (capture) data.Span[index].Action.Capture = true;
            Layout.Flush(data);
        }
        if (data.Root.State is not (RowState.Collecting or RowState.Complete) || index >= data.Submitted)
            throw new InvalidOperationException("The control has no result.");
        return ref data.Span[index];
    }
}
