using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.Rendering;

namespace TedToolkit.Hexa.UI;

internal struct ViewportMarquee
{
    private SceneSelection? _drag;
    private Vector2 _start, _end;
    internal SelectionMode Mode { get; private set; }

    internal bool Update(SceneSelection? selection, in Matrix4x4 camera, Vector2 origin, Vector2 extent)
    {
        var io = ImGui.GetIO();
        if (_drag is null)
        {
            if (selection is null || !ImGui.IsItemActivated()) return false;
            Mode = io.KeyCtrl ? SelectionMode.Toggle : io.KeyShift ? SelectionMode.Add : SelectionMode.Replace;
            if (!io.KeyAlt) return false;
            _drag = selection;
            _start = (io.MousePos - origin) / extent;
        }
        if (selection != _drag || ImGui.IsKeyPressed(ImGuiKey.Escape) || !ImGui.IsMousePosValid())
        {
            _drag = null;
            return true;
        }
        _end = Vector2.Clamp((io.MousePos - origin) / extent, Vector2.Zero, Vector2.One);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ((_end - _start) * extent).Length() >= io.MouseDragThreshold)
                _drag.Rectangle(camera, _start, _end, Mode);
            _drag = null;
        }
        return true;
    }

    internal readonly void Draw(SceneSelection selection, in Matrix4x4 camera, Vector2 origin, Vector2 extent)
    {
        using var clip = ImGuiRaii.ClipRect(origin, origin + extent, true);
        var draw = ImGui.GetWindowDrawList();
        for (int i = 0; i < selection.Count - 1; i++)
        {
            if (!selection.TryGetRectangle(i, camera, out var a, out var b)) continue;
            draw.AddRect(origin + a * extent, origin + b * extent, 0xFFEDD458);
        }
        if (_drag is null) return;
        var min = origin + Vector2.Min(_start, _end) * extent;
        var max = origin + Vector2.Max(_start, _end) * extent;
        draw.AddRectFilled(min, max, 0x36FFAA45);
        draw.AddRect(min, max, 0xFFFFCB70);
    }
}
