using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class ModelWindow(string? driver, bool assembly, bool editor) : GpuWindow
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
    private const int Columns = 64;
    private const float Pitch = 0.48f;
    private static readonly OrbitCamera FieldCamera = new() { Target = new(0, 0.2f, 0), Distance = 3, Pitch = 1, Yaw = 0.27f };
    private readonly Scene _scene = new();
    private Scene? _field;
    private bool _assembly = assembly, _culling = true;
    private SceneNode _body, _sleeve, _fasteners;
    private readonly SceneNode[] _bolts = new SceneNode[Fasteners], _washers = new SceneNode[Fasteners];
    private SceneSelection _selection = null!;
    private AssemblyEditor? _editor;
    private float _treeWidth = 0.19f, _viewWidth = 0.62f, _viewHeight = 0.54f, _narrowTree = 0.47f;
    private SceneNode? Selected => _selection.Primary;
    private FaceSelection? _face;
    private GizmoMode _tool = GizmoMode.Move;
    private readonly Dictionary<Mesh, FaceMap> _faces = new();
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
        var body = TurnedPart.Create(Device, _faces, RoundSides, [
            new(1.36f, -0.34f), new(1.4f, -0.30f), new(1.4f, -0.19f),
            new(1.37f, -0.17f), new(1.37f, -0.12f), new(1.4f, -0.10f),
            new(1.4f, 0.06f), new(1.36f, 0.1f), new(0.84f, 0.1f),
            new(0.77f, 0.17f), new(0.77f, 0.42f), new(0.72f, 0.47f),
            new(0.57f, 0.47f), new(0.57f, -0.34f)], textured: true);
        var sleeve = TurnedPart.Create(Device, _faces, RoundSides, [
            new(0.57f, -0.32f), new(0.57f, 0.47f), new(0.65f, 0.47f),
            new(0.65f, 0.53f), new(0.62f, 0.56f), new(0.47f, 0.56f),
            new(0.44f, 0.53f), new(0.44f, -0.32f)]);
        var bolt = TurnedPart.Create(Device, _faces, HexSides, [
            new(0.125f, 0.14f), new(0.125f, 0.25f), new(0.105f, 0.27f),
            new(0.052f, 0.27f), new(0.052f, 0.20f), new(0, 0.20f), new(0, 0.14f)], flat: true);
        var washer = TurnedPart.Create(Device, _faces, RoundSides, [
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
        _selection = new SceneSelection(_scene);
        if (_assembly) _panel.Camera = FieldCamera;
        else
        {
            _selection.Select(_sleeve);
            _face = new FaceSelection(_sleeve, sleeve, 4);
        }
        _status = $"HEXA    /    3D       Scene inspector    /    {Device.Driver}    /    {Device.UploadCount} mesh uploads";
        if (editor)
        {
            var parts = new List<AssemblyPart>
            {
                new(root, "Drive unit", 0), new(_body, "Housing", 1), new(_sleeve, "Sleeve", 1),
                new(_fasteners, "Fasteners", 1)
            };
            for (int i = 0; i < Fasteners; i++)
            {
                parts.Add(new(_bolts[i].Parent!.Value, $"Station {i + 1:00}", 2));
                parts.Add(new(_bolts[i], $"Bolt {i + 1:00}", 3));
                parts.Add(new(_washers[i], $"Washer {i + 1:00}", 3));
            }
            _editor = new AssemblyEditor(_selection, parts.ToArray());
            UpdateAssembly();
        }
    }

    protected override bool Draw()
    {
        using var window = Ui.Window("Mesh gallery").FillViewport().Borderless().Draw();
        if (_editor is { } linked)
        {
            DrawEditor(window, linked);
            return false;
        }
        window.Text(_status, Enamel);
        using (var row = window.Row())
        {
            if (row.CheckBox("4,096 bolts", ref _assembly))
            {
                _panel.Camera = _assembly ? FieldCamera : Home;
                _face = null;
            }
            row.CheckBox("Cull", ref _culling);
            row.CheckBox("Ortho", ref _panel.Camera.Orthographic);
            row.CheckBox("AA", ref _smooth);
            if (row.Button("Reset").Clicked())
            {
                _panel.Camera = _assembly ? FieldCamera : Home;
                _culling = true;
                _roughness = 0.27f;
                _fill = 4;
                _exploded = false;
                _showFasteners = _physical = _smooth = _texture = _ibl = true;
                _face = null;
                _selection.Clear();
            }
        }
        if (!_assembly)
        {
            using var row = window.Row();
            row.CheckBox("Bolts", ref _showFasteners);
            row.CheckBox("Lift", ref _exploded);
            row.CheckBox("PBR", ref _physical);
            row.CheckBox("Maps", ref _texture);
        }
        using (var grid = window.Grid(_assembly ? 1 : 2))
        {
            if (!_assembly)
                grid.Cell().Slider("Roughness").Range(0f, 1f).Disabled(!_physical).Draw(ref _roughness);
            grid.Cell().Slider("Fill").Range(0f, 20f).Disabled(!_assembly && !_physical).Draw(ref _fill);
        }
        using (var row = window.Row())
        {
            row.CheckBox("IBL", ref _ibl);
            row.Text(window.Available.X < 580 ? "Alt+drag selects    Ctrl toggles    Shift adds" :
                "Drag to orbit    Shift+drag to pan    Alt+drag to select    Ctrl toggles    Shift adds");
        }
        if (!_assembly) UpdateAssembly();
        var scene = _assembly ? _field ??= CreateField(_bolts[0].Mesh!) : _scene;
        if (_selection.Scene != scene) _selection = new SceneSelection(scene);
        _selection.Prune();
        DrawModel(window, scene);
        return false;
    }

    private void DrawEditor(Ui ui, AssemblyEditor linked)
    {
        bool narrow = ui.Available.X < 940;
        using (var bar = ui.Row())
        {
            bar.Text("HEXA    /    Assembly editor");
            bar.CheckBox("Ortho", ref _panel.Camera.Orthographic);
            bar.Spacer();
            if (bar.Button("Show all").Clicked()) linked.ShowAll();
            if (bar.Button("Home").Clicked()) _panel.Camera = Home;
        }
        ui.WrappedText(narrow ? "Alt+drag selects    Ctrl toggles    Shift adds" :
            "Drag to orbit    /    Shift+drag to pan    /    Alt+drag to select    /    Ctrl toggles    /    Shift adds    /    Esc cancels");
        ui.Spacing();
        if (narrow)
        {
            var stack = ui.Split("stack").Stacked().MinSizes(245, 200).Draw(ref _viewHeight);
            using (var view = stack.First()) DrawModel(view, _scene);
            using var bottom = stack.Second();
            var panes = bottom.Split("details").Border().MinSizes(185, 210).Draw(ref _narrowTree);
            using (var tree = panes.First()) linked.DrawTree(tree);
            using var properties = panes.Second();
            linked.DrawProperties(properties);
        }
        else
        {
            var panes = ui.Split("tree").Border().MinSizes(180, 720).Draw(ref _treeWidth);
            using (var tree = panes.First()) linked.DrawTree(tree);
            using var right = panes.Second();
            var details = right.Split("details").Border().MinSizes(420, 260).Draw(ref _viewWidth);
            using (var view = details.First()) DrawModel(view, _scene);
            using var properties = details.Second();
            linked.DrawProperties(properties);
        }
    }

    private void DrawModel(Ui ui, Scene scene)
    {
        if (!ui.Visible) return;
        if (_face is { Current: false } || _face?.Node != Selected) _face = null;
        bool fitAll, fitSelected;
        using (var row = ui.Row())
        {
            fitAll = row.Button("Fit all").Clicked();
            fitSelected = row.Button("Fit selected").Disabled(Selected is not { IsVisible: true }).Clicked();
            if (_face is { } selected) row.Text(_faces[selected.Source].Label(selected.Face));
            row.Spacer();
            if (row.Button("Move").Primary(_tool == GizmoMode.Move).Clicked()) _tool = GizmoMode.Move;
            if (row.Button("Rotate").Primary(_tool == GizmoMode.Rotate).Clicked()) _tool = GizmoMode.Rotate;
            if (row.Button("Scale").Primary(_tool == GizmoMode.Scale).Clicked()) _tool = GizmoMode.Scale;
            if (row.Button("Off").Clicked()) _tool = GizmoMode.None;
        }
        var size = ui.Available;
        size.Y -= 2 * ui.LineHeight;
        if ((fitAll || fitSelected) && size.X > 0 && size.Y > 0)
        {
            var pixels = size * global::Hexa.NET.ImGui.ImGui.GetIO().DisplayFramebufferScale;
            if (fitSelected) _panel.Camera.FitSelection(_selection, pixels.X / pixels.Y);
            else _panel.Camera.Fit(scene, pixels.X / pixels.Y);
        }
        long before = _panel.InstanceBytes;
        using (var view = ui.Viewport(_panel).Environment(_ibl ? _studio : null)
            .Size(size.X, size.Y).Culling(_culling).Selection(_selection).Gizmo(Selected, _tool)
            .Background(Canvas).Supersample(_smooth).Draw())
        {
            if (_physical || _assembly) view.Light(Light.Point(new(2, 1, -2), new(0.55f, 0.8f, 1), _fill, 6));
            if (view.Clicked()) _face = FaceSelection.From(_panel.ClickHit, _faces);
            if (_face?.Node != Selected) _face = null;
            view.Draw(scene);
            _face?.Draw(view, Device, _faces);
        }
        Span<byte> stats = stackalloc byte[128];
        if (System.Text.Unicode.Utf8.TryWrite(stats,
            $"Selected {_selection.Count}    Visible {_panel.VisibleParts}    Culled {_panel.CulledParts}    Boxes {_panel.BoundsVisited}    Upload {_panel.InstanceBytes - before} B",
            out int length)) ui.Text(stats[..length], Enamel);
    }

    private static Scene CreateField(Mesh bolt)
    {
        var field = new Scene(Columns * Columns);
        var brass = Material.Metal(new(0.96f, 0.59f, 0.19f));
        const float center = (Columns - 1) * 0.5f;
        for (int z = 0; z < Columns; z++)
        for (int x = 0; x < Columns; x++)
            field.Add(bolt).Position((x - center) * Pitch, 0, (z - center) * Pitch)
                .Material(x == z ? brass : Stainless);
        return field;
    }

    private void UpdateAssembly()
    {
        _fasteners.Visible = _showFasteners;
        var next = (_physical, _texture, _roughness, _exploded);
        if (_applied == next) return;
        float delta = (_exploded ? 0.21f : 0) - (_applied?.Lift == true ? 0.21f : 0);
        _applied = next;
        var bronze = _physical ? Material.Metal(new(0.96f, 0.59f, 0.19f), _roughness) : Material.Simple(Brass);
        var steel = _physical ? Stainless : Material.Simple(Steel);
        _body.Material = _physical ? Coating.WithMaps(_texture ? _paint : null) : Material.Simple(Enamel);
        _sleeve.Position += Vector3.UnitY * delta;
        _sleeve.Material = bronze;
        for (var i = 0; i < Fasteners; i++)
        {
            _washers[i].Material = bronze;
            _bolts[i].Position += Vector3.UnitY * delta;
            _bolts[i].Material = steel;
        }
    }
}
