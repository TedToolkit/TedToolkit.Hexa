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
    internal delegate T Read(in RowItem item);
    private readonly ItemSlot _slot;
    private readonly ref T _target;
    private readonly Read _read;

    internal LayoutEdit(ItemSlot slot, ref T target, Read read)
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

    internal static void Validate<T>(LayoutData root, scoped T edits) where T : ILayoutEdits, allows ref struct
    {
        root.ValidationPass++;
        if (edits.Validate(root) != root.EditCount)
            throw new InvalidOperationException("Pass every bound edit to the root Draw call.");
    }

    internal readonly struct None : ILayoutEdits
    {
        public int Validate(LayoutData root) => 0;
        public void Apply() { }
    }
}

/// <summary>Configure a deferred checkbox before binding an ordinary bool.</summary>
public readonly ref struct LayoutCheck
{
    private readonly Layout _layout;
    private readonly string _label;
    private readonly bool _disabled;

    internal LayoutCheck(Layout layout, string label, bool disabled = false)
    {
        _layout = layout;
        _label = label;
        _disabled = disabled;
    }

    /// <summary>Disable input for this checkbox.</summary>
    public LayoutCheck Disabled(bool disabled = true) => new(_layout, _label, disabled);

    /// <summary>Submit once and update the caller's value before returning.</summary>
    public bool Changed(ref bool value)
    {
        var slot = Queue(value);
        ref readonly var result = ref slot.ReadNow();
        value = result.Checked;
        return result.Changed;
    }

    /// <summary>Report the new value once after root submission if the user edited it.</summary>
    public void OnChange(bool value, Action<bool> action) => Queue(value).OnChange(action, Read);

    /// <summary>Pass the owner and new value to a static handler without a closure.</summary>
    public void OnChange<TState>(bool value, TState state, Action<TState, bool> action) where TState : class =>
        Queue(value).OnChange(state, action, Read);

    /// <summary>Queue a snapshot and retain the destination only in the returned binding.</summary>
    public LayoutEdit<bool> Bind(ref bool value)
    {
        var slot = Queue(value);
        return new(slot, ref value, Read);
    }

    private ItemSlot Queue(bool value) => _layout.Queue(new RowItem
    {
        Kind = ItemKind.CheckBox, Label = _label, Checked = value, Disabled = _disabled,
    });

    private static bool Read(in RowItem item) => item.Checked;
}

public readonly ref partial struct Layout
{
    /// <summary>Configure a checkbox before calling Changed(ref value).</summary>
    public LayoutCheck CheckBox(string label) => new(this, label);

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
    /// <summary>Return a measured cell for a reusable layout function.</summary>
    public Layout Cell(int? key = null) => Content.Cell(key: key);

    /// <summary>Configure a checkbox before calling Changed(ref value).</summary>
    public LayoutCheck CheckBox(string label) => Content.CheckBox(label);

    /// <summary>Bind a flexible single-line editor to a caller-owned string.</summary>
    public LayoutEdit<string> Bind(TextInputBuilder editor, ref string value)
    {
        editor.Validate(value, true);
        var slot = Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1, Inline = true });
        return new(slot, ref value, Read);
    }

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
