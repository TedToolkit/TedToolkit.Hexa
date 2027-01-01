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
    private const float ListShare = 0.4f;
    private float _listShare = ListShare;
    private readonly ConversationList _conversations = new(styled);
    private readonly Composer _composer = new(styled);
    private readonly LayoutSettings _settings = new();

    internal bool Light { get; private set; }

    internal void Draw()
    {
        using var window = Ui.Window("Hexa").FillViewport().Borderless().Draw();
        using (var header = window.Row())
        {
            header.Text("HEXA   /   UI Gallery");
            header.Spacer();
            // Keep Tab order left to right and give the page switch initial focus.
            var page = header.Button(_showLayouts ? "Chat###page" : "Layouts###page");
            var theme = header.Button(Light ? "Dark theme###theme" : "Light theme###theme").Ghost(styled);
            var reset = header.Button("Reset").Tooltip("Restore the sample to its initial state").Danger(styled);
            if (page.Clicked())
            {
                _showLayouts = !_showLayouts;
                _transition.Start(PageDuration, Easing.EaseOut);
            }
            if (theme.Clicked()) Light = !Light;
            if (reset.Clicked())
            {
                Light = false;
                _listShare = ListShare;
                _conversations.Reset();
                _composer.Reset();
                _settings.Reset();
                _layouts.Reset();
            }
        }

        window.Separator().Spacing();
        using var transition = _transition.FadeIn();
        if (_showLayouts)
        {
            _layouts.Draw(window);
            return;
        }
        var available = window.Available;
        var wide = available.X >= window.FontSize * WideLayoutEm;
        var panes = window.Split("chat").Stacked(!wide).Border()
            .MinSizes(window.FontSize * 12, window.FontSize * 18).Draw(ref _listShare);
        using (var list = panes.First())
            _conversations.Draw(list);

        using var details = panes.Second();
        _composer.Draw(details, _conversations.SelectedTitle, _settings.Gap, _settings.ShowExample);
        _settings.Draw();
    }
}
