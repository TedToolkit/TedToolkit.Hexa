using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.UI;

internal static class GizmoChecks
{
    internal static void Run(ImGuiIOPtr io)
    {
        var parent = new Scene().Group().Rotation(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2));
        parent.Scale = new(2, 1, 1);
        var target = parent.Group();
        var camera = new OrbitCamera();
        var gizmo = new ViewportGizmo();
        var gesture = new ViewportGesture();
        var mode = GizmoMode.Move;
        var size = new Vector2(400, 300);
        Vector2 center = default;
        bool Frame()
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Panel").FillViewport().Borderless().Draw();
                ImGui.InvisibleButton("mesh", size);
                var origin = ImGui.GetItemRectMin();
                center = origin + size / 2;
                var matrix = camera.Project(size.X / size.Y);
                bool captured = gizmo.Update(target, mode, matrix, origin, size);
                Require(captured || !gesture.Update(ref camera, size), "gizmo leaked click");
                gizmo.Draw(target, mode, matrix, origin, size);
                return captured;
            }
            finally { ImGui.EndFrame(); }
        }

        void Start()
        {
            io.AddMousePosEvent(center.X, center.Y - 50);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Require(Frame(), "capture");
            io.AddMousePosEvent(center.X, center.Y - 116);
            Require(Frame(), "drag");
        }

        void Release()
        {
            io.AddMouseButtonEvent(0, false);
            Frame();
            Require(camera.Yaw == 0 && camera.Pitch == 0 && camera.Target == default, "camera changed");
        }

        Frame();
        foreach (bool ortho in new[] { false, true })
        {
            camera.Orthographic = ortho;
            Start();
            var clip = Vector4.Transform(new Vector4(target.WorldMatrix.Translation, 1), camera.Project(4f / 3));
            Require(Math.Abs(clip.Y / clip.W * size.Y / 2 - 66) < 0.01f && target.Position.Y == 0, "projected delta");
            io.AddKeyEvent(ImGuiKey.Escape, true);
            Frame();
            io.AddKeyEvent(ImGuiKey.Escape, false);
            Release();
            Require(target.Transform == Transform.Identity, "rollback");
        }
        mode = GizmoMode.Rotate;
        Start();
        Release();
        Require(Vector3.Distance(Vector3.Transform(Vector3.UnitY, target.Rotation), Vector3.UnitZ) < 0.001f, "rotation");
        target.Transform = Transform.Identity;
        mode = GizmoMode.Scale;
        Start();
        Release();
        Require(target.Scale == new Vector3(2, 1, 1), "scale");
        Start();
        parent.Visible = false;
        Release();
        Require(target.Scale == new Vector3(2, 1, 1), "hidden rollback");
        parent.Visible = true;
        Start();
        target.Remove();
        Release();
        Require(!Frame(), "retired target");
        Console.WriteLine("Gizmo parent basis, capture, scale, rotation, Escape and retirement passed.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
