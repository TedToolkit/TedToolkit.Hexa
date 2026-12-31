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
    private readonly Scene _scene = new();
    private SceneNode _body, _sleeve, _fasteners;
    private readonly SceneNode[] _bolts = new SceneNode[Fasteners], _washers = new SceneNode[Fasteners];
    private SceneNode? _selected;
    private EnvironmentMap _studio = null!;
    private MaterialMaps _paint = null!;
    private bool _ibl = true, _texture = true;
    private Viewport _panel = null!;
    private string _status = null!;
    private static readonly Material Coating = Material.Paint(new(0.016f, 0.31f, 0.29f), 0.32f);
    private static readonly Material Stainless = Material.Metal(new(0.64f, 0.71f, 0.81f), 0.32f);
    private bool _physical = true;
    private float _roughness = 0.27f;
    private float _fill = 4;
    private bool _showFasteners = true;
    private bool _exploded;
    private bool _smooth = true;
    private (bool Physical, bool Texture, float Roughness, bool Lift)? _applied;

    protected override string? Driver => driver;

    protected override void Configure() => GalleryTheme.Load().Apply();

    protected override void Ready()
    {
        _panel = new Viewport(Device) { Camera = Home };
        var path = Path.Combine(AppContext.BaseDirectory, "Studio");
        _studio = Device.LoadEnvironment(path);
        _paint = Device.LoadMaps(Path.Combine(path, "paint.png"), Path.Combine(path, "normal.png"), Path.Combine(path, "orm.png"));
        var body = TurnedPart.Create(Device, RoundSides, [
            new(1.36f, -0.34f), new(1.4f, -0.30f), new(1.4f, -0.19f),
            new(1.37f, -0.17f), new(1.37f, -0.12f), new(1.4f, -0.10f),
            new(1.4f, 0.06f), new(1.36f, 0.1f), new(0.84f, 0.1f),
            new(0.77f, 0.17f), new(0.77f, 0.42f), new(0.72f, 0.47f),
            new(0.57f, 0.47f), new(0.57f, -0.34f)], textured: true);
        var sleeve = TurnedPart.Create(Device, RoundSides, [
            new(0.57f, -0.32f), new(0.57f, 0.47f), new(0.65f, 0.47f),
            new(0.65f, 0.53f), new(0.62f, 0.56f), new(0.47f, 0.56f),
            new(0.44f, 0.53f), new(0.44f, -0.32f)]);
        var bolt = TurnedPart.Create(Device, HexSides, [
            new(0.125f, 0.14f), new(0.125f, 0.25f), new(0.105f, 0.27f),
            new(0.052f, 0.27f), new(0.052f, 0.20f), new(0, 0.20f), new(0, 0.14f)], flat: true);
        var washer = TurnedPart.Create(Device, RoundSides, [
            new(0.165f, 0.1f), new(0.165f, 0.13f), new(0.155f, 0.14f),
            new(0.08f, 0.14f), new(0.08f, 0.1f)]);
        var root = _scene.Group();
        _body = root.Add(body);
        _sleeve = root.Add(sleeve);
        _fasteners = root.Group();
        for (var i = 0; i < Fasteners; i++)
        {
            var angle = i * MathF.Tau / Fasteners;
            var station = _fasteners.Group().Rotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle));
            _washers[i] = station.Add(washer).Position(BoltCircle, 0, 0);
            _bolts[i] = station.Add(bolt).Position(BoltCircle, 0, 0);
        }
        _selected = _bolts[^1];
        _status = $"HEXA    /    3D       Flange assembly    /    {Device.Driver}    /    {Device.UploadCount} mesh uploads";
    }

    protected override bool Draw()
    {
        using var window = Ui.Window("Mesh gallery").FillViewport().Borderless().Draw();
        window.Text(_status, Enamel);
        using (var row = window.Row())
        {
            row.CheckBox("Bolts", ref _showFasteners);
            row.CheckBox("Lift", ref _exploded);
            row.CheckBox("Ortho", ref _panel.Camera.Orthographic);
            row.CheckBox("AA", ref _smooth);
            row.CheckBox("PBR", ref _physical);
            if (row.Button("Reset").Clicked())
            {
                _panel.Camera = Home;
                _roughness = 0.27f;
                _fill = 4;
                _exploded = false;
                _showFasteners = _physical = _smooth = _texture = _ibl = true;
                _selected = null;
            }
        }
        using (var grid = window.Grid(2))
        {
            using (grid.Cell()) window.Slider("Roughness").Range(0f, 1f).Disabled(!_physical).Draw(ref _roughness);
            using (grid.Cell()) window.Slider("Fill").Range(0f, 20f).Disabled(!_physical).Draw(ref _fill);
        }
        using (var row = window.Row())
        {
            row.CheckBox("Maps", ref _texture);
            row.CheckBox("IBL", ref _ibl);
            row.Text("Click to select    /    Drag to orbit    /    Scroll to zoom");
        }
        using var view = window.Viewport(_panel).Environment(_ibl ? _studio : null)
            .Background(Canvas).Supersample(_smooth).Draw();
        if (_physical) view.Light(Light.Point(new(2, 1, -2), new(0.55f, 0.8f, 1), _fill, 6));
        UpdateAssembly();
        if (view.Clicked()) _selected = view.Pick(_scene)?.Node;
        view.Draw(_scene);
        if (_selected is { IsVisible: true } node) view.Outline(node).Draw();
        return false;
    }

    private void UpdateAssembly()
    {
        _fasteners.Visible = _showFasteners;
        var next = (_physical, _texture, _roughness, _exploded);
        if (_applied == next) return;
        _applied = next;
        var bronze = _physical ? Material.Metal(new(0.96f, 0.59f, 0.19f), _roughness) : Material.Simple(Brass);
        var steel = _physical ? Stainless : Material.Simple(Steel);
        var lift = _exploded ? 0.21f : 0;
        _body.Material = _physical ? Coating.WithMaps(_texture ? _paint : null) : Material.Simple(Enamel);
        _sleeve.Position(0, lift, 0).Material(bronze);
        for (var i = 0; i < Fasteners; i++)
        {
            _washers[i].Material = bronze;
            _bolts[i].Position(BoltCircle, lift, 0).Material(steel);
        }
    }
}
