using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.Rendering;

namespace TedToolkit.Hexa.UI;

internal struct ViewportGizmo
{
    private const float Length = 66;
    private SceneNode _node;
    private GizmoMode _mode;
    private Transform _start;
    private Vector2 _press;
    private Axis _axis;
    private int _active, _hover;

    // Along a local axis, screen displacement is t * speed / (1 + t * depth).
    // Invert that projection from the press pose rather than integrating mouse deltas.
    private readonly record struct Axis(Vector2 Direction, float Speed, float Depth, Vector3 Local);

    private static bool Project(SceneNode node, Matrix4x4 camera, Vector2 origin, Vector2 size,
        Span<Axis> axes, out Vector2 center)
    {
        center = default;
        if (!node.IsAlive || !node.IsVisible || node.Mesh is { IsDisposed: true }) return false;
        var parent = node.Parent?.WorldMatrix ?? Matrix4x4.Identity;
        var projection = parent * camera;
        var pose = node.Transform;
        var p = Vector4.Transform(new Vector4(pose.Position, 1), projection);
        if (!(p.W > 0 && p.Z >= 0 && p.Z <= p.W)) return false;
        var ndc = new Vector2(p.X, p.Y) / p.W;
        var half = size * new Vector2(0.5f, -0.5f);
        center = origin + size / 2 + ndc * half;
        if (!float.IsFinite(center.LengthSquared())) return false;
        for (int i = 0; i < 3; i++)
        {
            var local = Vector3.Transform(Unit(i), pose.Rotation);
            var v = Vector4.Transform(new Vector4(local, 0), projection);
            var delta = (new Vector2(v.X, v.Y) - ndc * v.W) * half / p.W;
            float speed = delta.Length();
            axes[i] = speed > 0.001f && float.IsFinite(speed)
                ? new(delta / speed, speed, v.W / p.W, local) : default;
        }
        return true;
    }

    private static Vector3 Unit(int i) => i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;

    internal void Cancel()
    {
        if (_active != 0 && _node.IsAlive) _node.Transform = _start;
        this = default;
    }

    internal bool Update(SceneNode node, GizmoMode mode, Matrix4x4 projection, Vector2 origin, Vector2 size)
    {
        var io = ImGui.GetIO();
        if (_active != 0)
        {
            if (node != _node || mode != _mode || !node.IsAlive || !node.IsVisible ||
                node.Mesh is { IsDisposed: true } || ImGui.IsKeyPressed(ImGuiKey.Escape))
            {
                Cancel();
                return true;
            }
            float drag = Vector2.Dot(io.MousePos - _press, _axis.Direction);
            if (float.IsFinite(drag) && ImGui.IsMousePosValid())
            {
                var basis = Unit(_active - 1);
                switch (mode)
                {
                    case GizmoMode.Move:
                        float divisor = _axis.Speed - drag * _axis.Depth;
                        if (divisor > _axis.Speed * 0.001f)
                            node.Position = _start.Position + _axis.Local * (drag / divisor);
                        break;
                    case GizmoMode.Rotate:
                        node.Rotation = _start.Rotation * Quaternion.CreateFromAxisAngle(basis, drag * MathF.PI / (2 * Length));
                        break;
                    case GizmoMode.Scale:
                        float factor = MathF.Pow(2, Math.Clamp(drag / Length, -10, 10));
                        node.Scale = _start.Scale * (Vector3.One + basis * (factor - 1));
                        break;
                }
            }
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) this = default;
            return true;
        }

        _hover = 0;
        Span<Axis> axes = stackalloc Axis[3];
        if (mode == GizmoMode.None || io.KeyShift || io.KeyAlt || !ImGui.IsItemHovered() ||
            !Project(node, projection, origin, size, axes, out var center)) return false;
        float best = 9;
        var offset = io.MousePos - center;
        for (int i = 0; i < axes.Length; i++)
        {
            var direction = axes[i].Direction;
            if (axes[i].Speed == 0) continue;
            float along = Math.Clamp(Vector2.Dot(offset, direction), 18, Length);
            float distance = (offset - direction * along).Length();
            if (distance >= best) continue;
            best = distance;
            _hover = i + 1;
        }
        if (_hover == 0 || !ImGui.IsItemActivated()) return false;
        _node = node;
        _mode = mode;
        _start = node.Transform;
        _press = io.MousePos;
        _active = _hover;
        _axis = axes[_active - 1];
        return true;
    }

    internal readonly void Draw(SceneNode node, GizmoMode mode, Matrix4x4 projection, Vector2 origin, Vector2 size)
    {
        Span<Axis> axes = stackalloc Axis[3];
        if (mode == GizmoMode.None || !Project(node, projection, origin, size, axes, out var center)) return;
        using var clip = ImGuiRaii.ClipRect(origin, origin + size, true);
        var list = ImGui.GetWindowDrawList();
        const uint shadow = 0xDF1A1410;
        for (int i = 0; i < axes.Length; i++)
        {
            if (axes[i].Speed == 0) continue;
            var dir = axes[i].Direction;
            var tip = center + dir * Length;
            uint color = (_active != 0 ? _active : _hover) == i + 1 ? 0xFF4AEAFFu :
                i == 0 ? 0xFF6761FFu : i == 1 ? 0xFF84ED58u : 0xFFFFAA45u;
            list.AddLine(center, tip, shadow, 5);
            list.AddLine(center, tip, color, 3);
            if (mode == GizmoMode.Move)
            {
                var side = new Vector2(-dir.Y, dir.X) * 6;
                list.AddTriangleFilled(tip + dir * 4, tip - dir * 10 + side, tip - dir * 10 - side, color);
            }
            else if (mode == GizmoMode.Rotate) list.AddCircle(tip, 7, color, 20, 3);
            else list.AddRectFilled(tip - new Vector2(5), tip + new Vector2(5), color);
            var label = tip + dir * 16 - new Vector2(4, 8);
            string text = i == 0 ? "X" : i == 1 ? "Y" : "Z";
            list.AddText(label + Vector2.One, shadow, text);
            list.AddText(label, color, text);
        }
        list.AddCircleFilled(center, 5, shadow);
        list.AddCircleFilled(center, 3, 0xFFFFFFFF);
    }
}
