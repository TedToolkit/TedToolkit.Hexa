using System.Numerics;
using TedToolkit.Hexa.Rendering;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class ModelWindow(string? driver) : GpuWindow
{
    private const int Fasteners = 8;
    private const float BoltCircle = 1.11f;
    private const int RoundSides = 128;
    private const int HexSides = 6;
    private static readonly Vector4 Steel = new(0.66f, 0.78f, 0.88f, 1);
    private static readonly Vector4 Brass = new(1, 0.68f, 0.29f, 1);
    private static readonly Vector4 Enamel = new(0.18f, 0.72f, 0.7f, 1);
    private static readonly Vector4 Canvas = new(0.103f, 0.136f, 0.19f, 1);
    private static readonly OrbitCamera Home = new() { Target = new(0, -0.21f, 0), Distance = 3.9f, Pitch = 0.62f, Yaw = 0.38f };
    private readonly Matrix4x4[] _placements = new Matrix4x4[Fasteners];
    private Mesh _body = null!, _sleeve = null!, _bolt = null!, _washer = null!;
    private Viewport _panel = null!;
    private string _status = null!;
    private bool _showFasteners = true;
    private bool _exploded;
    private bool _smooth = true;

    protected override string? Driver => driver;

    protected override void Configure() => GalleryTheme.Load().Apply();

    protected override void Ready()
    {
        _panel = new Viewport(Device) { Camera = Home };
        _body = TurnedPart.Create(Device, RoundSides, [
            new(1.36f, -0.34f), new(1.4f, -0.30f), new(1.4f, -0.19f),
            new(1.37f, -0.17f), new(1.37f, -0.12f), new(1.4f, -0.10f),
            new(1.4f, 0.06f), new(1.36f, 0.1f), new(0.84f, 0.1f),
            new(0.77f, 0.17f), new(0.77f, 0.42f), new(0.72f, 0.47f),
            new(0.57f, 0.47f), new(0.57f, -0.34f)]);
        _sleeve = TurnedPart.Create(Device, RoundSides, [
            new(0.57f, -0.32f), new(0.57f, 0.47f), new(0.65f, 0.47f),
            new(0.65f, 0.53f), new(0.62f, 0.56f), new(0.47f, 0.56f),
            new(0.44f, 0.53f), new(0.44f, -0.32f)]);
        _bolt = TurnedPart.Create(Device, HexSides, [
            new(0.125f, 0.14f), new(0.125f, 0.25f), new(0.105f, 0.27f),
            new(0.052f, 0.27f), new(0.052f, 0.20f), new(0, 0.20f), new(0, 0.14f)], flat: true);
        _washer = TurnedPart.Create(Device, RoundSides, [
            new(0.165f, 0.1f), new(0.165f, 0.13f), new(0.155f, 0.14f),
            new(0.08f, 0.14f), new(0.08f, 0.1f)]);
        for (var i = 0; i < Fasteners; i++)
            _placements[i] = Matrix4x4.CreateTranslation(BoltCircle, 0, 0)
                * Matrix4x4.CreateRotationY(i * MathF.Tau / Fasteners);
        _status = $"HEXA    /    3D       Flange assembly    /    {Device.Driver}    /    {Device.UploadCount} mesh uploads";
    }

    protected override bool Draw()
    {
        using var window = Ui.Window("Mesh gallery").FillViewport().Borderless().Draw();
        window.Text(_status, Enamel);
        using (var row = window.Row())
        {
            row.CheckBox("Bolts", ref _showFasteners);
            row.CheckBox("Explode", ref _exploded);
            row.CheckBox("Ortho", ref _panel.Camera.Orthographic);
            row.CheckBox("AA", ref _smooth);
            if (row.Button("Reset").Clicked()) _panel.Camera = Home;
        }
        window.Text("Drag to orbit     /     Scroll to zoom");
        using var view = window.Viewport(_panel).Background(Canvas).Supersample(_smooth).Draw();
        view.Mesh(_body).Color(Enamel).Draw();
        var lift = _exploded ? 0.21f : 0;
        view.Mesh(_sleeve).Transform(Matrix4x4.CreateTranslation(0, lift, 0)).Color(Brass).Draw();
        if (_showFasteners)
        {
            foreach (var placement in _placements)
            {
                view.Mesh(_washer).Transform(placement).Color(Brass).Draw();
                var bolt = placement;
                bolt.M42 += lift;
                view.Mesh(_bolt).Transform(bolt).Color(Steel).Draw();
            }
        }
        return false;
    }
}
