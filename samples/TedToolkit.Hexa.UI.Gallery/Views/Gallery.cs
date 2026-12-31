using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Motion;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class Gallery(bool styled, bool layouts = false, bool controls = false, bool functions = false)
{
    private static readonly TimeSpan PageDuration = TimeSpan.FromMilliseconds(160);
    private readonly LayoutGallery _layouts = new(styled, controls, functions);
    private Transition _transition;
    private bool _showLayouts = layouts;

    internal bool Animating => _transition.Running || (_showLayouts && _layouts.Animating);
    private const int WideLayoutEm = 45;
    private const int NarrowListLines = 18;
    private const int NarrowDetailsLines = 34;
    private const float ListWidthShare = 0.4f;
    private readonly ConversationList _conversations = new(styled);
    private readonly Composer _composer = new(styled);
    private readonly LayoutSettings _settings = new();

    internal bool Light { get; private set; }

    internal void Draw()
    {
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
        using var window = ImGuiRaii.Window("Hexa", ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        if (!window)
            return;

        using (var header = new Ui().Row())
        {
            header.Text("HEXA   /   UI Gallery");
            header.Spacer();
            // Keep Tab order left to right and give the page switch initial focus.
            var page = header.Button(_showLayouts ? "Chat###page" : "Layouts###page");
            var theme = header.Button(Light ? "Dark theme###theme" : "Light theme###theme");
            var reset = header.Button("Reset").Tooltip("Restore the sample to its initial state");
            if (styled)
            {
                theme.Ghost();
                reset.Danger();
            }
            if (page.Clicked())
            {
                _showLayouts = !_showLayouts;
                _transition.Start(PageDuration, Easing.EaseOut);
            }
            if (theme.Clicked()) Light = !Light;
            if (reset.Clicked())
            {
                Light = false;
                _conversations.Reset();
                _composer.Reset();
                _settings.Reset();
                _layouts.Reset();
            }
        }

        ImGui.Separator();
        ImGui.Spacing();
        using var transition = _transition.FadeIn();
        if (_showLayouts)
        {
            _layouts.Draw();
            return;
        }
        var available = ImGui.GetContentRegionAvail();
        var wide = available.X >= ImGui.GetFontSize() * WideLayoutEm;
        using (var pane = ImGuiRaii.Child("Library", new Vector2(wide ? available.X * ListWidthShare : 0,
                   wide ? 0 : ImGui.GetTextLineHeightWithSpacing() * NarrowListLines), ImGuiChildFlags.Borders))
        {
            if (pane)
                _conversations.Draw();
        }
        if (wide)
            ImGui.SameLine();
        using var details = ImGuiRaii.Child("Details", new Vector2(0, wide ? 0 : ImGui.GetTextLineHeightWithSpacing() * NarrowDetailsLines),
            ImGuiChildFlags.Borders);
        if (!details)
            return;

        _composer.Draw(_conversations.SelectedTitle, _settings.Gap, _settings.ShowExample);
        _settings.Draw();
    }
}
