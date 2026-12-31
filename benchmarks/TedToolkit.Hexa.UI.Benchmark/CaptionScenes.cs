using System.Text;
using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Benchmark;

internal sealed partial class CostScenes
{
    internal static readonly Scene[] Captions =
        [Scene.Chinese, Scene.Mixed, Scene.LongChinese, Scene.LongMixed, Scene.LongEnglish, Scene.VeryLong];

    // Eight distinct versions per slot. All of the long text is visible.
    private static readonly int[] Revisions = new int[ChurnCycle] { 1, 12, 103, 4, 25, 306, 7, 48 };
    private readonly string[][] _chinese = Revisions.Select(i => new[]
    {
        $"重置第{i}项", $"取消任务{i}", $"应用方案{i}", $"保存工作区{i}"
    }).ToArray();
    private readonly string[][] _mixed = Revisions.Select(i => new[]
    {
        $"重置 GPU {i}", $"取消 Build #{i}", $"应用主题 v{i}", $"保存到 Workspace {i}"
    }).ToArray();
    private readonly string[][] _longChinese = Revisions.Select(i => new[]
    {
        $"将第{i}个工作区的网络连接设置全部恢复为系统默认值",
        $"取消当前项目中尚未完成的第{i}个后台文件同步任务",
        $"将当前显示设置应用到工作区内所有已打开的窗口（方案{i}）",
        $"保存当前工作区的全部偏好设置并重新启动应用程序（版本{i}）"
    }).ToArray();
    private readonly string[][] _longMixed = Revisions.Select(i => new[]
    {
        $"将当前 Workspace {i} 的 GPU 渲染配置恢复为系统默认设置",
        $"取消 Build #{i} 并清理本地缓存及未完成的临时文件",
        $"把当前主题 Theme v{i} 应用到所有已打开的项目窗口",
        $"保存当前工作区设置到 Settings-{i}.json 并重新加载窗口"
    }).ToArray();
    private readonly string[][] _longEnglish = Revisions.Select(i => new[]
    {
        $"Restore default network and connection settings for workspace {i} now",
        $"Cancel the pending background synchronization task for workspace {i}",
        $"Apply display configuration {i} to all currently open project windows",
        $"Save all pending workspace preferences and restart application {i}"
    }).ToArray();

    private readonly string[][] _veryLong = Revisions.Select(i => new[]
    {
        $"将当前工作区中第{i}个项目的全部本地更改同步到远程服务器，并在完成后自动打开详细的同步报告以便检查文件版本、冲突记录和未上传的附件",
        $"保留 Workspace {i} 内尚未提交的文件，先把当前设置和历史版本导出到本地备份目录，然后再从上一份完整的配置快照中恢复项目"
    }).ToArray();

    internal static string CaptionFont => Environment.GetEnvironmentVariable("HEXA_CJK_FONT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc");

    internal static unsafe void ConfigureCaptions(bool requireFont, bool report = true)
    {
        const float size = 16;
        var io = ImGui.GetIO();
        // Keep even the longest buttons on screen and on the same line in both paths.
        io.DisplaySize = new(3840, 768);
        var path = CaptionFont;
        if (!File.Exists(path))
        {
            if (requireFont) throw new FileNotFoundException("Set HEXA_CJK_FONT to a Chinese font.", path);
            Console.WriteLine("CJK font unavailable. Checking layout and allocation with fallback glyphs.");
            return;
        }
        ImFontPtr font = io.Fonts.AddFontFromFileTTF(path, size);
        if (font.IsNull) throw new InvalidOperationException($"Cannot load {path}.");
        io.FontDefault = font;
        ImGui.GetStyle().FontSizeBase = size;
        if (report) Console.WriteLine($"Caption font {path} at {size} px");
    }

    private void VerifyCaptions(Scene scene)
    {
        var font = ImGui.GetIO().FontDefault;
        var min = int.MaxValue;
        var max = 0;
        for (var i = 0; i < ChurnCycle; i++)
        {
            foreach (var label in Labels(scene, i))
            {
                var bytes = Encoding.UTF8.GetByteCount(label);
                min = Math.Min(min, bytes);
                max = Math.Max(max, bytes);
                if (font.IsNull) continue;
                foreach (var c in label)
                    if (!font.IsGlyphInFont(c)) throw new InvalidOperationException($"Font lacks U+{(int)c:X4}.");
            }
        }
        var longLabels = scene is Scene.LongChinese or Scene.LongMixed or Scene.LongEnglish or Scene.VeryLong;
        const int firstNonInlineByteCount = 64;
        if (longLabels ? min < firstNonInlineByteCount : max >= firstNonInlineByteCount)
            throw new InvalidOperationException($"Unexpected UTF-8 length for {scene}.");
        Console.WriteLine($"{scene} uses {min}..{max} UTF-8 bytes per button.");
    }
}
