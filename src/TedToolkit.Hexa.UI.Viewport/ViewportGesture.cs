using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;

namespace TedToolkit.Hexa.UI;

internal struct ViewportGesture
{
    private bool _pressed, _dragged, _pan;

    // Bind the mode to the initial press. Releasing Shift first cannot turn a pan into a pick.
    internal bool Update(ref OrbitCamera camera, Vector2 extent, bool allowShiftClick = false)
    {
        var io = ImGui.GetIO();
        if (ImGui.IsItemActivated()) { _pressed = true; _dragged = false; _pan = io.KeyShift; }
        var drag = _pressed && ImGui.IsMouseDragging(ImGuiMouseButton.Left);
        var moving = drag && ImGui.IsItemActive();
        var wheel = ImGui.IsItemHovered() ? io.MouseWheel : 0;
        if (moving && _pan)
            camera.Pan(io.MouseDelta * io.DisplayFramebufferScale, extent * io.DisplayFramebufferScale);
        if ((moving && !_pan) || wheel != 0)
        {
            var rotation = moving && !_pan ? -io.MouseDelta * (MathF.PI / extent.Y) : Vector2.Zero;
            camera.Orbit(rotation, wheel * 0.12f);
        }
        _dragged |= drag;
        var click = _pressed && (!_pan || allowShiftClick) && !_dragged && ImGui.IsMouseReleased(ImGuiMouseButton.Left);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) _pressed = false;
        return click;
    }
}
