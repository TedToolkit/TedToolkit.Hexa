using System.Numerics;
using System.Text.Json;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Gallery;

// Optional settings for this sample only. Load once before the first frame.
internal sealed record GalleryTheme(string Font, float FontSize, float[] WindowPadding,
    float[] FramePadding, float[] ItemSpacing, float FrameRounding, float ChildRounding,
    float ScrollbarSize, float[] DarkWindow, float[] DarkPanel, float[] LightWindow,
    float[] LightPanel, float[] Accent, float[] Selection)
{
    internal static GalleryTheme Load()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "GalleryTheme.json"));
        return JsonSerializer.Deserialize<GalleryTheme>(file) ?? throw new InvalidDataException("Missing gallery theme.");
    }

    internal unsafe void Apply()
    {
        var font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), Font);
        if (File.Exists(font))
            ImGui.GetIO().Fonts.AddFontFromFileTTF(font, FontSize);

        var style = ImGui.GetStyle();
        style.FontSizeBase = FontSize;
        style.WindowPadding = new Vector2(WindowPadding);
        style.FramePadding = new Vector2(FramePadding);
        style.ItemSpacing = new Vector2(ItemSpacing);
        style.FrameRounding = FrameRounding;
        style.ChildRounding = ChildRounding;
        style.ScrollbarSize = ScrollbarSize;
        SetColors(false, this);
    }

    internal static void SetColors(bool light, GalleryTheme? theme)
    {
        if (light)
            ImGui.StyleColorsLight();
        else
            ImGui.StyleColorsDark();

        if (theme is null)
            return;

        var colors = ImGui.GetStyle().Colors;
        colors[(int)ImGuiCol.WindowBg] = new Vector4(light ? theme.LightWindow : theme.DarkWindow);
        colors[(int)ImGuiCol.ChildBg] = new Vector4(light ? theme.LightPanel : theme.DarkPanel);
        colors[(int)ImGuiCol.ButtonActive] = new Vector4(theme.Accent);
        colors[(int)ImGuiCol.Header] = new Vector4(theme.Selection);
    }
}
