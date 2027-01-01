using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;

namespace TedToolkit.Hexa.UI.Gallery;

internal readonly record struct AssemblyPart(SceneNode Node, string Name, int Depth);

// Stable keys belong to the adapter. Neither tree row numbers nor shared meshes identify occurrences.
internal sealed class AssemblyEditor
{
    private readonly AssemblyPart[] _parts;
    private readonly Transform[] _initial;
    private readonly Dictionary<SceneNode, int> _keys = new();
    private readonly HashSet<int> _marked = new();
    private readonly SceneSelection _selection;
    private long _revision = -1;
    private int _rotationKey = -1;
    private Quaternion _rotation;
    private Vector3 _angles;
    internal TreeViewState Tree { get; } = new();
    internal int? ActiveKey { get; private set; }
    internal IReadOnlySet<int> Marked => _marked;

    internal AssemblyEditor(SceneSelection selection, AssemblyPart[] parts)
    {
        _selection = selection;
        _parts = parts;
        _initial = new Transform[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            _keys.Add(parts[i].Node, i);
            _initial[i] = parts[i].Node.Transform;
        }
        Refresh();
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Depth < 2) Tree.SetExpanded(i, true);
        Sync();
    }

    internal void Refresh()
    {
        var rows = new TreeItem[_parts.Length];
        int count = 0;
        for (int i = 0; i < _parts.Length; i++)
        {
            var part = _parts[i];
            if (!part.Node.IsAlive) continue;
            string name = part.Node.IsVisible ? part.Name : part.Name + "  (hidden)";
            rows[count++] = new(i, name, part.Depth);
        }
        Tree.SetItems(rows.AsSpan(0, count));
    }

    internal void Sync()
    {
        _selection.Prune();
        if (_revision == _selection.Revision) return;
        _revision = _selection.Revision;
        _marked.Clear();
        for (int i = 0; i < _selection.Count; i++)
            if (_keys.TryGetValue(_selection[i], out var key)) _marked.Add(key);
        ActiveKey = _selection.Primary is { } node && _keys.TryGetValue(node, out int active) ? active : null;
        if (ActiveKey is int selected) Tree.Reveal(selected);
    }

    internal void Activate(int key, SelectionMode mode)
    {
        var part = _parts[key].Node;
        if (!part.IsAlive) return;
        if (!part.IsVisible)
        {
            for (SceneNode? current = part; current is { } node; current = node.Parent)
                node.Visible = true;
            Refresh();
        }
        _selection.Select(part, mode);
        Sync();
    }

    internal void DrawTree(Ui ui)
    {
        if (!ui.Visible) return;
        Sync();
        ui.Separator("Assembly");
        using var list = ui.Child().Draw();
        if (list.TreeView("parts", Tree).Activated(_marked, out int key))
        {
            var io = ImGui.GetIO();
            Activate(key, io.KeyCtrl ? SelectionMode.Toggle : io.KeyShift ? SelectionMode.Add : SelectionMode.Replace);
        }
    }

    internal void HidePrimary()
    {
        if (_selection.Primary is not { IsAlive: true } node) return;
        node.Visible = false;
        Refresh();
        Sync();
    }

    internal void ShowAll()
    {
        foreach (var part in _parts)
        {
            var node = part.Node;
            if (node.IsAlive) node.Visible = true;
        }
        Refresh();
    }

    internal static Vector3 Degrees(Quaternion rotation)
    {
        var m = Matrix4x4.CreateFromQuaternion(rotation);
        float pitch = MathF.Asin(Math.Clamp(-m.M32, -1, 1));
        bool pole = MathF.Abs(m.M32) >= 0.999999f;
        float yaw = pole ? MathF.Atan2(-m.M13, m.M11) : MathF.Atan2(m.M31, m.M33);
        float roll = pole ? 0 : MathF.Atan2(m.M12, m.M22);
        return new Vector3(pitch, yaw, roll) * (180 / MathF.PI) + Vector3.Zero;
    }

    internal static Quaternion Rotation(Vector3 degrees)
    {
        var r = degrees * (MathF.PI / 180);
        return Quaternion.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
    }

    internal void DrawProperties(Ui ui)
    {
        if (!ui.Visible) return;
        Sync();
        ui.Separator("Properties");
        if (ActiveKey is not int key)
        {
            ui.WrappedText("Select a part in the tree or viewport. Select a hidden row to show it again.");
            return;
        }
        var part = _parts[key];
        var node = part.Node;
        ui.Text(part.Name, new Vector4(0.34f, 0.88f, 0.8f, 1));
        if (_selection.Count > 1) ui.WrappedText("Editing the primary selection only.");
        using var grid = ui.PropertyGrid("occurrence", key);
        bool visible = node.Visible;
        if (grid.CheckBox("Visible", ref visible) && !visible)
        {
            HidePrimary();
            return;
        }
        using (grid.Group("Local transform"))
        {
            var pose = node.Transform;
            var position = pose.Position;
            // Preserve the user's Euler representation while dragging through a pole.
            if (_rotationKey != key || _rotation != pose.Rotation)
            {
                _rotationKey = key;
                _rotation = pose.Rotation;
                _angles = Degrees(pose.Rotation);
            }
            var scale = pose.Scale;
            if (grid.Vector("Position", ref position) && float.IsFinite(position.LengthSquared()))
                node.Position = position;
            if (grid.Vector("Rotation (degrees)", ref _angles))
            {
                node.Rotation = Rotation(_angles);
                _rotation = node.Rotation;
            }
            if (grid.Vector("Scale", ref scale) && float.IsFinite(scale.LengthSquared()) &&
                MathF.Min(MathF.Min(scale.X, scale.Y), scale.Z) >= 0.001f) node.Scale = scale;
        }
        ui.Spacing();
        if (ui.Button("Reset transform").Clicked()) node.Transform = _initial[key];
    }
}
