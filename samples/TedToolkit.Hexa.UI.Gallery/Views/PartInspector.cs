using System.Numerics;

using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal enum Finish { Steel, Brass, Paint }

internal record struct PartProperties
{
    internal bool Visible;
    internal Finish Finish;
    internal float Scale;
    internal Vector3 Position;
}
internal readonly record struct PartChange(int Key, PartProperties Before, PartProperties After);

// The application owns the draft and undo policy. A selection change abandons uncommitted edits.
internal sealed class PartInspector
{
    private static readonly (Finish Value, string Text)[] Finishes =
        [(Finish.Steel, "Steel"), (Finish.Brass, "Brass"), (Finish.Paint, "Paint")];
    private readonly PartProperties[] _parts;
    private int _key = -1;
    private PartChange? _undo;
    internal PartProperties Draft;

    internal PartInspector(int count)
    {
        _parts = new PartProperties[count];
        Array.Fill(_parts, new PartProperties { Visible = true, Scale = 1 });
    }

    internal PartProperties this[int key] => _parts[key];
    internal bool Dirty => _key >= 0 && _parts[_key] != Draft;
    internal bool CanUndo => !Dirty && _undo is { } change && change.Key == _key;

    internal void Select(int key)
    {
        if (_key == key) return;
        Draft = _parts[key];
        _key = key;
    }

    internal void Cancel() => Draft = _parts[_key];

    internal PartChange? Apply()
    {
        if (!Dirty) return null;
        var change = new PartChange(_key, _parts[_key], Draft);
        _parts[_key] = change.After;
        _undo = change;
        return change;
    }

    internal void Undo()
    {
        if (!CanUndo || _undo is not { } change) return;
        Draft = _parts[_key] = change.Before;
        _undo = null;
    }

    internal void Draw(Ui ui, int key, string parent, bool styled)
    {
        if (!ui.Visible) return;
        Select(key);
        using var grid = ui.PropertyGrid("part", key);
        using (grid.Group("Appearance"))
        {
            grid.Text("Assembly", parent);
            grid.CheckBox("Visible", ref Draft.Visible);
            grid.Select("Finish", ref Draft.Finish, Finishes);
        }
        using (grid.Group("Transform"))
        {
            grid.Number("Scale", ref Draft.Scale, 0.1f, 4f);
            grid.Vector("Position", ref Draft.Position);
        }
        ui.Spacing();
        using var actions = ui.Row();
        if (actions.Button("Undo").Disabled(!CanUndo).Clicked()) Undo();
        actions.Spacer();
        if (actions.Button("Apply").Primary(styled).Disabled(!Dirty).Clicked()) Apply();
        if (actions.Button("Cancel").Disabled(!Dirty).Clicked()) Cancel();
    }
}
