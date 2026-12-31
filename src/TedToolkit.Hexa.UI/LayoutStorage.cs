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
        ArgumentOutOfRangeException.ThrowIfNegative(containers);
        ArgumentOutOfRangeException.ThrowIfNegative(itemsPerContainer);
        var frame = _current ??= new();
        for (var i = 0; i < containers; i++)
        {
            var data = frame.At(i);
            data.Items.EnsureCapacity(itemsPerContainer);
            data.PrefixWeights.EnsureCapacity(itemsPerContainer);
        }
    }

    /// <summary>Release the thread's retained capacity after the last draw, for example at shutdown.</summary>
    public static void Release()
    {
        _current?.Reset();
        _current = null;
    }

    internal static LayoutLease Rent(LayoutMode mode, float? gap, LayoutData? root = null)
    {
        var frame = _current ??= new();
        var context = ImGui.GetCurrentContext();
        if (context.IsNull)
            throw new InvalidOperationException("Create an ImGui context before declaring a layout.");
        var number = ImGui.GetFrameCount();
        if (frame.Context != context || frame.Number != number)
        {
            frame.Reset();
            frame.Context = context;
            frame.Number = number;
        }
        var data = frame.At(frame.Used++);
        data.Mode = mode;
        data.Gap = gap;
        data.Root = root ?? data;
        return new LayoutLease(data, data.Generation);
    }

    internal static bool InFrame => _current is { } frame &&
        frame.Context == ImGui.GetCurrentContext() && !frame.Context.IsNull && frame.Number == ImGui.GetFrameCount();

    private sealed class Frame
    {
        private readonly List<LayoutData> _containers = [];
        internal ImGuiContextPtr Context;
        internal int Number;
        internal int Used;

        internal LayoutData At(int index)
        {
            if (index == _containers.Count)
                _containers.Add(new LayoutData());
            return _containers[index];
        }

        internal void Reset()
        {
            for (var i = 0; i < Used; i++)
                _containers[i].Reset();
            Used = 0;
        }
    }
}

internal sealed class LayoutData
{
    internal readonly List<RowItem> Items = [];
    internal readonly List<long> PrefixWeights = [];
    internal LayoutData Root = null!;
    internal LayoutComponent? Owner;
    internal LayoutSurface? Surface;
    internal HashSet<(bool Automatic, int Id)>? Mounts;
    internal bool HasComponents;
    internal long Generation;
    internal RowState State;
    internal LayoutMode Mode;
    internal float? Gap;
    internal float MinWidth;
    internal int Columns;
    internal int? ClickedIndex;

    internal Span<RowItem> Span => CollectionsMarshal.AsSpan(Items);

    internal void Reset()
    {
        Generation++;
        Items.Clear();
        PrefixWeights.Clear();
        Owner = null;
        Surface = null;
        Mounts?.Clear();
        HasComponents = false;
        Root = null!;
        State = RowState.Collecting;
        ClickedIndex = null;
    }
}

internal readonly record struct LayoutLease(LayoutData Data, long Generation)
{
    internal LayoutData Get(RowState expected)
    {
        if (Data is null || Data.Generation != Generation || !LayoutStorage.InFrame)
            throw new InvalidOperationException("Layout handle is outside its frame.");
        if (Data.Root.State != expected)
            throw new InvalidOperationException(expected == RowState.Complete
                ? "Draw the root before reading results." : "The layout has already been submitted.");
        return Data;
    }
}

internal enum RowState : byte { Collecting, Drawing, Complete }

internal readonly ref struct ItemSlot(LayoutLease lease, int index)
{
    internal ref RowItem Configuration => ref lease.Get(RowState.Collecting).Span[index];
    internal ref readonly RowItem Result => ref lease.Get(RowState.Complete).Span[index];
}
