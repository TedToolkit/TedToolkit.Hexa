using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

namespace TedToolkit.Hexa.UI.Benchmark;

// The checks compile these same workloads without taking a BenchmarkDotNet dependency.
internal sealed class CostScenes
{
    internal enum Scene { Toolbar, Preferences, Documents, Actions, OneResponse, AllResponses, KnownWidth, Translated, Conditional }

    private const string Title = "Workspace";
    private const int Maximum = 100;
    private readonly string[] _commands = ["New", "Open", "Save", "Undo", "Redo", "Build", "Test", "Publish"];
    private readonly string[] _options = ["Sync", "Alerts", "Backups", "Spell check", "Autosave", "Line numbers", "Word wrap", "Hints"];
    private readonly string[] _levels = ["Volume", "Zoom", "Brightness", "Opacity"];
    private readonly string[] _documents = Enumerable.Range(1, 10_000).Select(i => $"Document {i}").ToArray();
    private readonly string[] _actions = ["Reset", "Cancel", "Apply", "Save changes"];
    private readonly string[] _translated = ["Zurücksetzen", "Abbrechen", "Anwenden", "Änderungen speichern"];
    private readonly string[] _fewer = ["Cancel", "Save changes"];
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

    private string[] Labels(Scene scene, int frame) => (frame & 1) == 0 ? _actions : scene switch
    {
        Scene.Translated => _translated,
        Scene.Conditional => _fewer,
        _ => _actions,
    };

    internal void Native(Scene scene, int frame)
    {
        var visible = ImGui.Begin(Title);
        try
        {
            if (!visible) throw new InvalidOperationException("Benchmark window is hidden.");
            switch (scene)
            {
                case Scene.Toolbar:
                    for (var i = 0; i < _commands.Length; i++)
                    {
                        if (i != 0) ImGui.SameLine();
                        if (ImGui.Button(_commands[i])) Activate();
                    }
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
                case Scene.OneResponse:
                case Scene.AllResponses:
                case Scene.KnownWidth:
                case Scene.Translated:
                case Scene.Conditional:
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
                    }
                    break;
            }
        }
        finally { ImGui.End(); }
    }

    internal void Fluent(Scene scene, int frame)
    {
        using var window = Ui.Window(Title).Draw();
        if (!window.Visible) throw new InvalidOperationException("Benchmark window is hidden.");
        switch (scene)
        {
            case Scene.Toolbar:
                for (var i = 0; i < _commands.Length; i++)
                {
                    if (i != 0) window.SameLine();
                    if (window.Button(_commands[i]).Clicked()) Activate();
                }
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
                using (var row = window.Row().Align(Alignment.End).Draw())
                    foreach (var label in Labels(scene, frame))
                        row.Button(label).OnClick(_activate);
                break;
            case Scene.OneResponse:
            case Scene.AllResponses:
                using (var row = window.Row().Align(Alignment.End).Draw())
                {
                    for (var i = 0; i < _actions.Length; i++)
                    {
                        var button = row.Button(_actions[i]);
                        if (i == 0 || scene == Scene.AllResponses) button.CaptureResponse();
                        button.OnClick(_activate);
                    }
                }
                break;
        }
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
        VerifyFrame(scene, 0);
        if (scene is Scene.Translated or Scene.Conditional)
        {
            VerifyFrame(scene, 1);
            VerifyFrame(scene, 2);
        }
    }

    private void VerifyFrame(Scene scene, int frame)
    {
        for (var i = 0; i < 3; i++)
        {
            Begin();
            Native(scene, frame);
            ImGui.Render();
        }
        var data = ImGui.GetDrawData();
        if (data.CmdListsCount != 1 || data.TotalVtxCount == 0)
            throw new InvalidOperationException($"Missing {scene} geometry.");
        var vertices = data.CmdLists[0].VtxBuffer;
        var expected = new ImDrawVert[vertices.Size];
        for (var i = 0; i < vertices.Size; i++) expected[i] = vertices[i];
        var indices = data.TotalIdxCount;
        Begin();
        Fluent(scene, frame);
        ImGui.Render();
        data = ImGui.GetDrawData();
        if (data.CmdListsCount != 1 || data.TotalVtxCount != expected.Length || data.TotalIdxCount != indices)
            throw new InvalidOperationException($"{scene} draw counts differ.");
        vertices = data.CmdLists[0].VtxBuffer;
        for (var i = 0; i < expected.Length; i++)
        {
            var v = vertices[i];
            if (v.Pos != expected[i].Pos || v.Uv != expected[i].Uv || v.Col != expected[i].Col)
                throw new InvalidOperationException($"{scene} vertex {i} differs at {v.Pos} vs {expected[i].Pos}.");
        }
    }
}
