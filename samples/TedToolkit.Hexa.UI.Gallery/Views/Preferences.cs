using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Styles;
using TedToolkit.Hexa.UI.Themes;

namespace TedToolkit.Hexa.UI.Gallery;

// Ordinary methods can compose a page. Only the data needs to survive a frame.
internal sealed partial class Preferences
{
    private bool _network = true;
    private bool _display = true;
    private bool _sound;
    private (bool Network, bool Display, bool Sound)? _attempt;
    private static readonly TimeSpan SimulatedSaveTime = TimeSpan.FromSeconds(2);

    internal void Draw(bool jade, bool chinese, ImFontPtr bold = default)
    {
        using var window = Ui.Window("Preferences").FillViewport().Borderless().Draw();
        const float CardWidthEm = 13;
        using (ImGuiRaii.Font(bold, 0, enable: !bold.IsNull))
        {
            window.Text(jade ? "HEXA     /     JADE" : "HEXA     /     INDIGO", ImGui.GetStyle().Colors[(int)ImGuiCol.TextLink]);
            window.Heading(chinese ? "工作区偏好" : "Workspace preferences");
        }
        window.Spacing();
        using (var grid = window.Grid().MinWidth(window.FontSize * CardWidthEm).Draw())
        {
            Setting(grid, Badge.Network, chinese ? "网络" : "Network", chinese ? "显示连接延迟" : "Show latency", ref _network);
            Setting(grid, Badge.Display, chinese ? "显示" : "Display", chinese ? "显示分辨率" : "Show resolution", ref _display);
            Setting(grid, Badge.Sound, chinese ? "声音" : "Sound", chinese ? "播放提示音" : "Play alerts", ref _sound);
        }

        var current = (_network, _display, _sound);
        var count = Convert.ToInt32(_network) + Convert.ToInt32(_display) + Convert.ToInt32(_sound);
        window.Spacing();
        using (var row = window.Row().Draw())
        {
            row.Muted(chinese ? ChineseCount[count] : EnglishCount[count]);
            row.Spacer();
            if (SaveAction.IsRunning)
                row.Button(chinese ? "取消" : "Cancel").Ghost().Disabled(!SaveAction.CanCancel).OnClick(SaveAction.CancelAction);
            else
                row.Button(chinese ? "恢复默认" : "Reset").Ghost().OnClick(ResetDefaultsAction);
            row.Button(chinese ? "保存设置" : "Save").Primary()
                .BusyText(chinese ? "保存中…" : "Saving...").OnClick(SaveAction);
        }
        if (_attempt is null || SaveAction.IsRunning) return;
        if (SaveAction.Error is { } error)
            window.Muted(error.Message);
        else if (SaveAction.IsCanceled)
            window.Muted(chinese ? "已取消保存" : "Save canceled");
        else if (_attempt == current)
            window.Muted(chinese ? "已保存到当前会话" : "Saved for this session");
    }

    [UiAction]
    private void ResetDefaults()
    {
        _network = _display = true;
        _sound = false;
        _attempt = null;
    }

    [UiAction]
    private Task SaveAsync(CancellationToken token)
    {
        _attempt = (_network, _display, _sound);
        return Task.Delay(SimulatedSaveTime, token);
    }

    private static readonly string[] ChineseCount = ["全部关闭", "已启用 1 项", "已启用 2 项", "已启用 3 项"];
    private static readonly string[] EnglishCount = ["All off", "1 enabled", "2 enabled", "3 enabled"];

    private static void Setting(Layout grid, Badge badge, string title, string label, ref bool enabled)
    {
        using var card = grid.Card().Gap(ImGui.GetTextLineHeight() + ImGui.GetStyle().FramePadding.Y).Draw();
        card.Add(badge);
        card.Text(title).CheckBox(label).Draw(ref enabled);
    }

    // Only the custom vector artwork needs a measured native leaf.
    private sealed class Badge : Component
    {
        internal static readonly Badge Network = new();
        internal static readonly Badge Display = new();
        internal static readonly Badge Sound = new();
        private const float SizeEm = 2.375f;

        public override Vector2 Measure(float availableWidth) => new(ImGui.GetFontSize() * SizeEm);

        public override void Draw(Vector2 size)
        {
            var list = ImGui.GetWindowDrawList();
            var origin = ImGui.GetCursorScreenPos();
            var center = origin + size / 2;
            var color = ImGui.GetColorU32(ImGuiCol.CheckMark);
            var radius = MathF.Min(size.X, size.Y) / 4;
            var stroke = Math.Max(1, radius / 5);
            list.AddRectFilled(origin, origin + size, ImGui.GetColorU32(ImGuiCol.FrameBg), ImGui.GetStyle().FrameRounding);
            if (this == Network)
            {
                list.AddCircle(center, radius, color, 0, stroke);
                list.AddLine(center - Vector2.UnitX * radius, center + Vector2.UnitX * radius, color, stroke);
                list.AddEllipse(center, new Vector2(.4f, 1) * radius, color, 0, 0, stroke);
            }
            else if (this == Display)
            {
                list.AddRect(center - new Vector2(1, .8f) * radius, center + new Vector2(1, .5f) * radius, color, stroke, stroke);
                var foot = center + Vector2.UnitY * radius;
                list.AddLine(center + Vector2.UnitY * (radius / 2), foot, color, stroke);
                list.AddLine(foot - Vector2.UnitX * (radius / 2), foot + Vector2.UnitX * (radius / 2), color, stroke);
            }
            else
            {
                const int BarsPerSide = 2;
                for (var i = -BarsPerSide; i <= BarsPerSide; i++)
                {
                    var middle = center + Vector2.UnitX * (i * stroke * 2);
                    var half = Vector2.UnitY * (radius - Math.Abs(i) * stroke * 1.5f);
                    list.AddLine(middle - half, middle + half, color, stroke);
                }
            }
            ImGui.Dummy(size);
        }
    }
}
