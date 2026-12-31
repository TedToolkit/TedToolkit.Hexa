using System.Numerics;
using System.Runtime.CompilerServices;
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
        var number = context.FrameCount;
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

    // Internal submission only. The lease checks the live context and frame
    // before entering the measurement and positioning pass.
    internal static ImGuiContextPtr ActiveContext => _current!.Context;

    internal static int NextLayoutScope() => NextScope(_current!);

    private static int NextScope(Frame frame)
    {
        // The current ID seed already distinguishes windows and pushed IDs.
        // The ordinal is local to that seed. Native widget IDs still use PushID.
        ref var ids = ref frame.Context.CurrentWindow.IDStack;
        var parent = ids[ids.Size - 1];
        // Most frames use a single window and ID stack. Its ordinal lives
        // directly on the frame, including after a visit to another parent.
        if (frame.FirstCount == 0) frame.FirstParent = parent;
        if (parent == frame.FirstParent) return frame.FirstCount++;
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

    internal static bool InFrame
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var context = ImGui.GetCurrentContext();
            // Only dereference the live context, never the one retained by the frame.
            return !context.IsNull && _current is { } frame &&
                frame.Context == context && frame.Number == context.FrameCount;
        }
    }

    private sealed class Frame
    {
        private readonly List<LayoutData> _containers = [];
        internal readonly Dictionary<uint, int> Scopes = [];
        internal ImGuiContextPtr Context;
        internal int Number;
        internal int Used;
        internal uint FirstParent;
        internal int FirstCount;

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
            Used = FirstCount = 0;
            Scopes.Clear();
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
    internal int ParentIndex;
    internal int Submitted;
    internal Vector2 Origin, Extent, Cursor;
    internal int Column, Scope;
    internal float Width;
    internal float? ActionLeft;
    internal List<LayoutCallback>? Callbacks;
    internal int EventCount;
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
        EventCount = 0;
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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal LayoutData Current()
    {
        if (Data is null || Data.Generation != Generation || !LayoutStorage.InFrame)
            throw new InvalidOperationException("Layout handle is outside its frame.");
        return Data;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Layout FinishButton()
    {
        if (Skipped) return default;
        Configuration.Action.Finished = true;
        return new Layout(lease.Data);
    }

    internal bool Skipped => lease.Data is null;

    internal void Register()
    {
        if (!Skipped) lease.Get(RowState.Collecting).Root.EditCount++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnClick(object action)
    {
        if (Skipped) return;
        ArgumentNullException.ThrowIfNull(action);
        ref var item = ref Configuration;
        if (item.HasCallback) throw DuplicateEvent();
        item.HasCallback = true;
        item.Action.Button.Primary = action;
        item.Action.Button.Running |= action is AsyncAction { IsRunning: true };
        item.Action.PrimaryOrder = ++lease.Data.Root.EventCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnRightClick(object action)
    {
        if (Skipped) return;
        ArgumentNullException.ThrowIfNull(action);
        ref var slot = ref Configuration.Action;
        if (slot.Button.Secondary is not null) throw DuplicateEvent();
        slot.Button.Secondary = action;
        slot.Button.Running |= action is AsyncAction { IsRunning: true };
        slot.SecondaryOrder = ++lease.Data.Root.EventCount;
    }

    internal void OnClick<TState>(TState state, Action<TState> action) where TState : class =>
        Register(action, state, null, static (in LayoutCallback c) => ((Action<TState>)c.Handler)((TState)c.State!));

    internal void OnChange<T>(Action<T> action, ReadValue<T> read) =>
        Register(action, null, read, static (in LayoutCallback c) => ((Action<T>)c.Handler)(c.Value<T>()));

    internal void OnChange<TState, T>(TState state, Action<TState, T> action, ReadValue<T> read)
        where TState : class =>
        Register(action, state, read, static (in LayoutCallback c) => ((Action<TState, T>)c.Handler)((TState)c.State!, c.Value<T>()));

    private void Register(Delegate handler, object? state, Delegate? reader, InvokeCallback invoke)
    {
        if (Skipped) return;
        ArgumentNullException.ThrowIfNull(handler);
        ref var item = ref Configuration;
        if (item.HasCallback) throw DuplicateEvent();
        item.HasCallback = true;
        var owner = lease.Data;
        var order = ++owner.Root.EventCount;
        (owner.Root.Callbacks ??= []).Add(new(owner, index, handler, state, reader, invoke, order));
    }

    private static InvalidOperationException DuplicateEvent() =>
        new("A control can register one callback per event.");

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
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var data = lease.Get(RowState.Collecting);
            ref var item = ref data.Span[index];
            if (index < data.Submitted || item.Action.Finished)
                throw new InvalidOperationException("This control has already been submitted.");
            return ref item;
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

    private ref readonly RowItem Read(bool request)
    {
        if (Skipped) return ref Empty;
        var data = lease.Current();
        if (request && data.Root.State == RowState.Collecting && index >= data.Submitted)
        {
            if (data.Span[index].Kind == ItemKind.Button) data.Span[index].Action.Finished = true;
            Layout.Flush(data);
        }
        if (data.Root.State is not (RowState.Collecting or RowState.Complete) || index >= data.Submitted)
            throw new InvalidOperationException("The control has no result.");
        return ref data.Span[index];
    }
}
