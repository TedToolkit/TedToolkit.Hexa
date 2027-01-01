using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

namespace TedToolkit.Hexa.UI.Benchmark;

// The checks compile these same workloads without taking a BenchmarkDotNet dependency.
internal sealed partial class CostScenes
{
    internal enum Scene
    {
        Toolbar, DirectEvents, Preferences, EditorEvents, Documents, Actions, OneRight, AllRight, SiblingRead, KnownWidth,
        Translated, Conditional, Combined, Rotating, Churn, Accented, HiddenId, Window, Child, ReusedChild,
        Chinese, Mixed, LongChinese, LongMixed, LongEnglish, VeryLong
    }

    private const string Title = "Workspace";
    private const string Settings = "Settings";
    private const int InitialWidth = 800, InitialHeight = 560, ChildHeight = 180;
    private static readonly WindowBuilder SettingsWindow = Ui.Window(Settings).Size(InitialWidth, InitialHeight).Resizable(false);
    private static readonly ChildBuilder SettingsChild = Ui.Current.Child().Height(ChildHeight).Border().HorizontalScroll();
    private bool _open = true;
    private const int Maximum = 100;
    private readonly string[] _commands = ["New", "Open", "Save", "Undo", "Redo", "Build", "Test", "Publish"];
    private readonly string[] _options = ["Sync", "Alerts", "Backups", "Spell check", "Autosave", "Line numbers", "Word wrap", "Hints"];
    private readonly string[] _levels = ["Volume", "Zoom", "Brightness", "Opacity"];
    private readonly string[] _documents = Enumerable.Range(1, 10_000).Select(i => $"Document {i}").ToArray();
    private readonly string[] _actions = ["Reset", "Cancel", "Apply", "Save changes"];
    private readonly string[] _translated = ["Zurücksetzen", "Abbrechen", "Anwenden", "Änderungen speichern"];
    private readonly string[] _fewer = ["Cancel", "Save changes"];
    private readonly string[] _fewerTranslated = ["Abbrechen", "Änderungen speichern"];
    private readonly string[] _french = ["Rétablir", "Annuler", "Appliquer", "Enregistrer les modifications"];
    // Beyond the caption history, each return is a cache miss.
    private const int ChurnCycle = 8;
    private readonly string[][] _changing = Enumerable.Range(0, ChurnCycle)
        .Select(i => new[] { $"Reset {i}", $"Cancel {i}", $"Apply {i}", $"Save changes {i}" }).ToArray();
    private readonly string[][] _accented = Enumerable.Range(0, ChurnCycle)
        .Select(i => new[] { $"Rétablir {i}", $"Précédent {i}", $"Définir {i}", $"Appliqué {i}" }).ToArray();
    private readonly string[][] _hidden = Enumerable.Range(0, ChurnCycle)
        .Select(i => new[] { $"Reset {i}###reset", $"Cancel {i}###cancel", $"Apply {i}###apply", $"Save changes {i}###save" }).ToArray();
    private float _knownWidth;
    private readonly bool[] _enabled;
    private readonly int[] _values;
    private readonly Action _activate;
    private int _selected;
    private int _activations;

    internal CostScenes()
    {
        _enabled = new bool[_options.Length];
        _values = new int[_levels.Length];
        Array.Fill(_values, Maximum / 2);
        _activate = Activate;
    }

    private void Activate() => _activations++;

    [UiAction] private void Toggle(bool value) => _enabled[0] = value;
    [UiAction] private void SetLevel(int value) => _values[0] = value;

    // Inputs are prebuilt, so these timings exclude application string construction.
    private string[] Labels(Scene scene, int frame) => scene switch
    {
        Scene.Translated when (frame & 1) != 0 => _translated,
        Scene.Conditional when (frame & 1) != 0 => _fewer,
        Scene.Combined => (frame % 4) switch
        {
            1 => _fewerTranslated,
            2 => _translated,
            3 => _fewer,
            _ => _actions,
        },
        Scene.Churn => _changing[frame % ChurnCycle],
        Scene.Accented => _accented[frame % ChurnCycle],
        Scene.HiddenId => _hidden[frame % ChurnCycle],
        Scene.Chinese => _chinese[frame % ChurnCycle],
        Scene.Mixed => _mixed[frame % ChurnCycle],
        Scene.LongChinese => _longChinese[frame % ChurnCycle],
        Scene.LongMixed => _longMixed[frame % ChurnCycle],
        Scene.LongEnglish => _longEnglish[frame % ChurnCycle],
        Scene.VeryLong => _veryLong[frame % ChurnCycle],
        Scene.Rotating => (frame % 3) switch { 1 => _translated, 2 => _french, _ => _actions },
        _ => _actions,
    };

    internal void Native(Scene scene, int frame)
    {
        if (scene is Scene.Window or Scene.Child or Scene.ReusedChild)
        {
            NativeSettings(scene);
            return;
        }
        var visible = ImGui.Begin(Title);
        try
        {
            if (!visible) throw new InvalidOperationException("Benchmark window is hidden.");
            switch (scene)
            {
                case Scene.DirectEvents:
                    for (var i = 0; i < _commands.Length; i++)
                    {
                        if (i != 0) ImGui.SameLine();
                        if (ImGui.Button(_commands[i])) _activate();
                        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) _activate();
                    }
                    break;
                case Scene.Toolbar:
                    for (var i = 0; i < _commands.Length; i++)
                    {
                        if (i != 0) ImGui.SameLine();
                        if (ImGui.Button(_commands[i])) Activate();
                    }
                    break;
                case Scene.EditorEvents:
                    var enabled = _enabled[0];
                    var level = _values[0];
                    if (ImGui.Checkbox(_options[0], ref enabled)) ToggleAction(enabled);
                    if (ImGui.SliderInt(_levels[0], ref level, 0, Maximum, ImGuiSliderFlags.AlwaysClamp)) SetLevelAction(level);
                    break;
                case Scene.Preferences:
                    for (var i = 0; i < _options.Length; i++)
                        ImGui.Checkbox(_options[i], ref _enabled[i]);
                    for (var i = 0; i < _levels.Length; i++)
                        ImGui.SliderInt(_levels[i], ref _values[i], 0, Maximum, ImGuiSliderFlags.AlwaysClamp);
                    break;
                case Scene.Documents:
                    var clipper = ImGui.ImGuiListClipper();
                    try
                    {
                        clipper.Begin(_documents.Length, ImGui.GetTextLineHeightWithSpacing());
                        while (clipper.Step())
                            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                                if (ImGui.Selectable(_documents[i], _selected == i)) _selected = i;
                    }
                    finally
                    {
                        clipper.End();
                        clipper.Destroy();
                    }
                    break;
                case Scene.Actions:
                case Scene.OneRight:
                case Scene.AllRight:
                case Scene.SiblingRead:
                case Scene.KnownWidth:
                case Scene.Translated:
                case Scene.Conditional:
                case Scene.Combined:
                case Scene.Rotating:
                case Scene.Churn:
                case Scene.Accented:
                case Scene.HiddenId:
                case Scene.Chinese:
                case Scene.Mixed:
                case Scene.LongChinese:
                case Scene.LongMixed:
                case Scene.LongEnglish:
                case Scene.VeryLong:
                    var labels = Labels(scene, frame);
                    var width = _knownWidth;
                    if (scene != Scene.KnownWidth || width == 0)
                    {
                        var style = ImGui.GetStyle();
                        var padding = 2 * style.FramePadding.X;
                        width = style.ItemSpacing.X * (labels.Length - 1);
                        foreach (var label in labels)
                            width += MathF.Ceiling(ImGui.CalcTextSize(label, true).X + padding);
                        if (scene == Scene.KnownWidth) _knownWidth = width;
                    }
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width);
                    for (var i = 0; i < labels.Length; i++)
                    {
                        if (i != 0) ImGui.SameLine();
                        if (ImGui.Button(labels[i])) _activate();
                        if ((scene is Scene.AllRight or Scene.SiblingRead || scene == Scene.OneRight && i == 0)
                            && ImGui.IsItemClicked(ImGuiMouseButton.Right)) _activate();
                    }
                    break;
            }
        }
        finally { ImGui.End(); }
    }

    internal void Fluent(Scene scene, int frame)
    {
        if (scene is Scene.Window or Scene.Child or Scene.ReusedChild)
        {
            FluentSettings(scene);
            return;
        }
        using var window = Ui.Window(Title).Draw();
        if (!window.Visible) throw new InvalidOperationException("Benchmark window is hidden.");
        switch (scene)
        {
            case Scene.DirectEvents:
                for (var i = 0; i < _commands.Length; i++)
                {
                    if (i != 0) window.SameLine();
                    window.Button(_commands[i]).OnClick(_activate).OnRightClick(_activate).Draw();
                }
                break;
            case Scene.Toolbar:
                for (var i = 0; i < _commands.Length; i++)
                {
                    if (i != 0) window.SameLine();
                    if (window.Button(_commands[i]).Clicked()) Activate();
                }
                break;
            case Scene.EditorEvents:
                window.CheckBox(_options[0]).OnChange(ToggleAction).Draw(_enabled[0])
                    .Slider(_levels[0]).Range(0, Maximum).OnChange(SetLevelAction).Draw(_values[0]);
                break;
            case Scene.Preferences:
                for (var i = 0; i < _options.Length; i++)
                    window.CheckBox(_options[i]).Draw(ref _enabled[i]);
                for (var i = 0; i < _levels.Length; i++)
                    window.Slider(_levels[i]).Range(0, Maximum).Draw(ref _values[i]);
                break;
            case Scene.Documents:
                foreach (var i in window.VisibleRows(_documents.Length, window.LineHeight))
                    if (window.Selectable(_documents[i], _selected == i)) _selected = i;
                break;
            case Scene.Actions:
            case Scene.KnownWidth:
            case Scene.Translated:
            case Scene.Conditional:
            case Scene.Combined:
            case Scene.Rotating:
            case Scene.Churn:
            case Scene.Accented:
            case Scene.HiddenId:
            case Scene.Chinese:
            case Scene.Mixed:
            case Scene.LongChinese:
            case Scene.LongMixed:
            case Scene.LongEnglish:
            case Scene.VeryLong:
                using (var row = window.Row(Alignment.End))
                    foreach (var label in Labels(scene, frame))
                        row.Button(label).OnClick(_activate).Draw();
                break;
            case Scene.SiblingRead:
                using (var row = window.Row(Alignment.End))
                {
                    var first = row.Button(_actions[0]).OnClick(_activate).OnRightClick(_activate);
                    RowButton last = first;
                    for (var i = 1; i < _actions.Length; i++)
                        last = row.Button(_actions[i]).OnClick(_activate).OnRightClick(_activate);
                    _ = first.Clicked();
                    _ = last.Clicked();
                }
                break;
            case Scene.OneRight:
            case Scene.AllRight:
                using (var row = window.Row(Alignment.End))
                {
                    for (var i = 0; i < _actions.Length; i++)
                    {
                        var button = row.Button(_actions[i]).OnClick(_activate);
                        if (i == 0 || scene == Scene.AllRight) button = button.OnRightClick(_activate);
                        button.Draw();
                    }
                }
                break;
        }
    }

    private void NativeSettings(Scene scene)
    {
        ImGui.SetNextWindowSize(new Vector2(InitialWidth, InitialHeight), ImGuiCond.FirstUseEver);
        var visible = ImGui.Begin(Settings, ref _open, ImGuiWindowFlags.NoResize);
        try
        {
            if (!visible) throw new InvalidOperationException("Settings window is hidden.");
            if (scene == Scene.Window) return;
            var shown = ImGui.BeginChild("Options", new Vector2(0, ChildHeight),
                ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
            try
            {
                if (!shown) throw new InvalidOperationException("Settings child is hidden.");
                ImGui.Checkbox(_options[0], ref _enabled[0]);
                ImGui.SliderInt(_levels[0], ref _values[0], 0, Maximum, ImGuiSliderFlags.AlwaysClamp);
            }
            finally { ImGui.EndChild(); }
        }
        finally { ImGui.End(); }
    }

    private void FluentSettings(Scene scene)
    {
        using var window = scene == Scene.ReusedChild
            ? SettingsWindow.Draw(ref _open)
            : Ui.Window(Settings).Size(InitialWidth, InitialHeight).Resizable(false).Draw(ref _open);
        if (!window.Visible) throw new InvalidOperationException("Settings window is hidden.");
        if (scene == Scene.Window) return;
        using var child = scene == Scene.ReusedChild
            ? SettingsChild.Draw()
            : window.Child().Height(ChildHeight).Border().HorizontalScroll().Draw();
        if (!child.Visible) throw new InvalidOperationException("Settings child is hidden.");
        child.CheckBox(_options[0]).Draw(ref _enabled[0])
             .Slider(_levels[0]).Range(0, Maximum).Draw(ref _values[0]);
    }

    internal static void Begin()
    {
        ImGui.NewFrame();
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
    }

    // Only the untimed preflight copies vertices. Keep the native and fluent inputs identical.
    internal void Verify(Scene scene)
    {
        var captions = Captions.Contains(scene);
        if (captions) VerifyCaptions(scene);
        var cycle = scene switch
        {
            Scene.Translated or Scene.Conditional => 2,
            Scene.Combined => 4,
            Scene.Rotating => 3,
            Scene.Churn or Scene.Accented or Scene.HiddenId => ChurnCycle,
            _ when captions => ChurnCycle,
            _ => 0,
        };
        // Check the very first frame of each transition and the return to the initial state.
        for (var frame = 0; frame <= cycle; frame++) VerifyFrame(scene, frame);
    }

    private void VerifyFrame(Scene scene, int frame)
    {
        for (var i = 0; i < 3; i++)
        {
            Begin();
            Native(scene, frame);
            ImGui.Render();
        }
        var expected = Capture(scene.ToString());
        Begin();
        Fluent(scene, frame);
        ImGui.Render();
        CheckGeometry(scene.ToString(), expected);
    }

    internal readonly record struct Geometry(int Indices, ImDrawVert[][] Lists);

    internal static Geometry Capture(string scene)
    {
        var data = ImGui.GetDrawData();
        if (data.CmdListsCount == 0 || data.TotalVtxCount == 0)
            throw new InvalidOperationException($"Missing {scene} geometry.");
        var expected = new ImDrawVert[data.CmdListsCount][];
        for (var list = 0; list < expected.Length; list++)
        {
            var vertices = data.CmdLists[list].VtxBuffer;
            expected[list] = new ImDrawVert[vertices.Size];
            for (var i = 0; i < vertices.Size; i++) expected[list][i] = vertices[i];
        }
        return new(data.TotalIdxCount, expected);
    }

    internal static void CheckGeometry(string scene, Geometry geometry) =>
        CompareGeometry(scene, geometry, Capture(scene));

    private static void CompareGeometry(string scene, Geometry geometry, Geometry actual)
    {
        var (indices, expected) = geometry;
        if (actual.Lists.Length != expected.Length || actual.Indices != indices)
            throw new InvalidOperationException($"{scene} draw counts differ.");
        for (var list = 0; list < expected.Length; list++)
        {
            var vertices = actual.Lists[list];
            var reference = expected[list];
            if (vertices.Length != reference.Length) throw new InvalidOperationException($"{scene} vertex counts differ.");
            for (var i = 0; i < reference.Length; i++)
            {
                var v = vertices[i];
                if (v.Pos != reference[i].Pos || v.Uv != reference[i].Uv || v.Col != reference[i].Col)
                    throw new InvalidOperationException($"{scene} list {list} vertex {i} differs at {v.Pos} vs {reference[i].Pos}.");
            }
        }
    }
}
