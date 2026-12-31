#if NET9_0_OR_GREATER
using System.Numerics;

namespace TedToolkit.Hexa.UI;

/// <summary>Stack-only edits consumed by the owning root. Implementations are supplied by UI.</summary>
public interface ILayoutEdits
{
    internal int Validate(LayoutData root);
    internal void Apply();
}

/// <summary>One caller-owned reference and a frame-local value slot. Pass to Draw in the same frame.</summary>
public readonly ref struct LayoutEdit<T> : ILayoutEdits
{
    private readonly ItemSlot _slot;
    private readonly ref T _target;
    private readonly ReadValue<T> _read;

    internal LayoutEdit(ItemSlot slot, ref T target, ReadValue<T> read)
    {
        _slot = slot;
        _target = ref target;
        _read = read;
        slot.Register();
    }

    int ILayoutEdits.Validate(LayoutData root)
    {
        _slot.Validate(root);
        return 1;
    }

    void ILayoutEdits.Apply()
    {
        ref readonly var item = ref _slot.Result;
        if (item.Changed)
            _target = _read(in item);
    }
}

/// <summary>Combines stack-only bindings for a larger fixed form without an array or boxing.</summary>
public readonly ref struct EditPair<TLeft, TRight> : ILayoutEdits
    where TLeft : ILayoutEdits, allows ref struct
    where TRight : ILayoutEdits, allows ref struct
{
    private readonly TLeft _left;
    private readonly TRight _right;
    internal EditPair(TLeft left, TRight right)
    {
        _left = left;
        _right = right;
    }

    int ILayoutEdits.Validate(LayoutData root) => _left.Validate(root) + _right.Validate(root);
    void ILayoutEdits.Apply()
    {
        _left.Apply();
        _right.Apply();
    }
}

/// <summary>Combine any number of fixed bindings while keeping references on the caller's stack.</summary>
public static class Edits
{
    /// <summary>Group two edits or groups for a single root submission.</summary>
    public static EditPair<TLeft, TRight> Combine<TLeft, TRight>(TLeft left, TRight right)
        where TLeft : ILayoutEdits, allows ref struct
        where TRight : ILayoutEdits, allows ref struct => new(left, right);
}

public readonly ref partial struct Layout
{
    /// <summary>Apply explicit stack edits before callbacks and component notifications.</summary>
    public Vector2 Draw<T>(scoped T edits, float? width = null) where T : ILayoutEdits, allows ref struct
    {
        if (_lease.Data is null) return default;
        var root = GetRoot();
        root.ValidationPass++;
        if (edits.Validate(root) != root.EditCount)
            throw new InvalidOperationException("Pass every bound edit to the root Draw call.");
        var size = Present(root, width);
        root.State = RowState.Complete;
        edits.Apply();
        Dispatch(root);
        return size;
    }

    /// <summary>Submit two bindings and write back before component notification.</summary>
    public Vector2 Draw<T1, T2>(scoped T1 first, scoped T2 second, float? width = null)
        where T1 : ILayoutEdits, allows ref struct
        where T2 : ILayoutEdits, allows ref struct => Draw(Edits.Combine(first, second), width);

    /// <summary>Submit three bindings and write back before component notification.</summary>
    public Vector2 Draw<T1, T2, T3>(scoped T1 first, scoped T2 second, scoped T3 third, float? width = null)
        where T1 : ILayoutEdits, allows ref struct
        where T2 : ILayoutEdits, allows ref struct
        where T3 : ILayoutEdits, allows ref struct => Draw(Edits.Combine(first, second), third, width);
}

public readonly ref partial struct DeferredRow
{
    /// <summary>Submit the row, apply edits and notify nested components.</summary>
    public void Draw<T>(scoped T edits, float? width = null) where T : ILayoutEdits, allows ref struct =>
        Content.Draw(edits, width);

    /// <summary>Bind a flexible single-line editor to a caller-owned string.</summary>
    public LayoutEdit<string> Bind(TextInputBuilder editor, ref string value) =>
        new(QueueInput(editor, value), ref value, Read);

    private static string Read(in RowItem item) => item.Edit.Value;

    /// <summary>Submit two bindings, including those declared in child cells.</summary>
    public void Draw<T1, T2>(scoped T1 first, scoped T2 second, float? width = null)
        where T1 : ILayoutEdits, allows ref struct
        where T2 : ILayoutEdits, allows ref struct => Draw(Edits.Combine(first, second), width);

    /// <summary>Submit three bindings, including those declared in child cells.</summary>
    public void Draw<T1, T2, T3>(scoped T1 first, scoped T2 second, scoped T3 third, float? width = null)
        where T1 : ILayoutEdits, allows ref struct
        where T2 : ILayoutEdits, allows ref struct
        where T3 : ILayoutEdits, allows ref struct => Draw(Edits.Combine(first, second), third, width);
}

public readonly ref partial struct LayoutCheck
{
    /// <summary>Queue a snapshot and retain the destination only in the returned binding.</summary>
    public LayoutEdit<bool> Bind(ref bool value) => new(Queue(value), ref value, Read);
}

public readonly ref partial struct LayoutTextInput
{
    /// <summary>Bind a string snapshot for write-back by the owning Draw.</summary>
    public LayoutEdit<string> Bind(ref string value) => new(Queue(value), ref value, Read);
}

public readonly ref partial struct LayoutRange<T>
{
    /// <summary>Bind a numeric snapshot for write-back by the owning Draw.</summary>
    public LayoutEdit<T> Bind(ref T value) => new(Queue(value), ref value, Read);
}
#endif
