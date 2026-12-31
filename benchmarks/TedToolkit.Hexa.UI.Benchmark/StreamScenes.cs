using System.Buffers;
using System.Diagnostics;
using System.Text;
using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Benchmark;

internal sealed partial class CostScenes
{
    internal enum Cold { OneGlyph, Buttons, Reply, Growing }
    internal enum StreamMode { Snapshot, Utf8Delta, StringDelta }
    internal const int Steps = 128;
    private const int ChatWidth = 640;
    private const string FirstReply = "正在分析当前工作区的中文输入法设置。首次加载字体后，继续检查窗口布局、性能数据和测试结果。";
    private const string FirstGlyph = "Status: 新";
    private readonly string[] _prefixes = new string[Steps];
    private readonly string[] _chunks = new string[Steps];
    private readonly byte[][] _deltas = new byte[Steps][];
    private ArrayBufferWriter<byte> _reply = null!;

    internal string Prefix(int step) => _prefixes[step];
    internal int ReplyBytes => _reply.WrittenCount;

    internal void PrepareStream()
    {
        string[] chunks = ["正在检查", " **Workspace** ", "中的配置，", "接下来运行 ", "`dotnet test`", "。\n",
            "本次修改", "保留了中文", "输入法和 ", "GPU ", "渲染设置。", "进度：", "50% ## ", "继续分析", "日志。", "\n"];
        var text = new StringBuilder();
        for (var i = 0; i < Steps; i++)
        {
            var chunk = chunks[i % chunks.Length];
            _chunks[i] = chunk;
            _deltas[i] = Encoding.UTF8.GetBytes(chunk);
            _prefixes[i] = text.Append(chunk).ToString();
        }
        _reply = new(Encoding.UTF8.GetMaxByteCount(text.Length));
    }

    // Every cold sample uses independent window, atlas and layout storage.
    internal static unsafe void OpenChat(bool requireFont)
    {
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        ConfigureCaptions(requireFont, report: false);
        io.DisplaySize = new(ChatWidth, 768);
    }

    internal static void CloseChat(ImGuiContextPtr context)
    {
        LayoutStorage.Release();
        ImGui.DestroyContext(context);
    }

    internal readonly record struct ColdSample(long Ticks, long Bytes, int Glyphs, Geometry[] Frames);

    internal ColdSample FirstDraw(Cold scene, bool fluent)
    {
        var source = scene switch
        {
            Cold.Buttons => string.Concat(_chinese[0]),
            Cold.OneGlyph => FirstGlyph,
            Cold.Growing => "请检查工作区网络设置并保存当前文件然后重新启动程序",
            _ => FirstReply,
        };
        var glyphs = source.Where(c => c >= '一' && c <= '鿿').Distinct().ToArray();
        var growing = scene == Cold.Growing;
        if (growing && glyphs.Length != source.Length)
            throw new InvalidOperationException("Growing needs one distinct Han glyph per step.");
        var frames = new Geometry[growing ? source.Length : 1];
        var buffer = new ArrayBufferWriter<byte>(Encoding.UTF8.GetMaxByteCount(source.Length));
        var context = ImGui.CreateContext();
        try
        {
            OpenChat(requireFont: true);
            // Pay window creation, Latin glyphs and managed capacity growth up front.
            for (var i = 0; i < 2; i++)
            {
                Begin();
                if (fluent) Fluent(Scene.Actions, 0);
                else Native(Scene.Actions, 0);
                ImGui.Render();
            }
            long ticks = 0, maxBytes = 0;
            for (var step = 0; step < frames.Length; step++)
            {
                Begin();
                var baked = ImGui.GetFontBaked();
                var cold = growing ? glyphs.AsSpan(step, 1) : glyphs.AsSpan();
                foreach (var c in cold)
                    if (!baked.ContainerFont.IsGlyphInFont(c) || baked.IsGlyphLoaded(c))
                        throw new InvalidOperationException($"Expected an available cold glyph U+{(int)c:X4}.");

                var before = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                if (scene == Cold.Buttons)
                {
                    if (fluent) Fluent(Scene.Chinese, 0);
                    else Native(Scene.Chinese, 0);
                }
                else if (growing)
                {
                    Encoding.UTF8.GetBytes(source.AsSpan(step, 1), buffer);
                    DrawReply(fluent, null, buffer.WrittenSpan);
                }
                else DrawReply(fluent, source, default);
                ImGui.Render();
                ticks += Stopwatch.GetTimestamp() - start;
                maxBytes = Math.Max(maxBytes, GC.GetAllocatedBytesForCurrentThread() - before);
                foreach (var c in cold)
                    if (!baked.IsGlyphLoaded(c)) throw new InvalidOperationException($"Missing U+{(int)c:X4} on first draw.");
                frames[step] = Capture(scene.ToString());
            }
            return new(ticks, maxBytes, glyphs.Length, frames);
        }
        finally { CloseChat(context); }
    }

    internal void StreamFrame(bool fluent, StreamMode mode, int step)
    {
        Begin();
        if (mode != StreamMode.Snapshot)
        {
            if (step == 0) _reply.ResetWrittenCount();
            if (mode == StreamMode.Utf8Delta) _reply.Write(_deltas[step]);
            else Encoding.UTF8.GetBytes(_chunks[step].AsSpan(), _reply);
            DrawReply(fluent, null, _reply.WrittenSpan);
        }
        else DrawReply(fluent, _prefixes[step], default);
        ImGui.Render();
    }

    private static unsafe void DrawReply(bool fluent, string? text, ReadOnlySpan<byte> utf8)
    {
        if (fluent)
        {
            using var chat = Ui.Window(Title).Draw();
            if (text is null) chat.WrappedText(utf8);
            else chat.WrappedText(text);
            return;
        }

        var visible = ImGui.Begin(Title);
        try
        {
            if (!visible) throw new InvalidOperationException("Hidden preview.");
            ImGui.PushTextWrapPos(0);
            try
            {
                if (text is not null) ImGui.TextUnformatted(text);
                else
                {
                    fixed (byte* start = utf8)
                        ImGui.TextUnformatted(start, start + utf8.Length);
                }
            }
            finally { ImGui.PopTextWrapPos(); }
        }
        finally { ImGui.End(); }
    }

    internal void VerifyStream()
    {
        StreamFrame(false, StreamMode.Snapshot, 0);
        foreach (var mode in Enum.GetValues<StreamMode>())
        {
            for (var step = 0; step < Steps; step++)
            {
                StreamFrame(false, StreamMode.Snapshot, step);
                var expected = Capture("snapshot");
                StreamFrame(true, mode, step);
                CheckGeometry("streamed prefix", expected);
            }
        }
        // Reuse the same buffer with a short prefix. Old bytes remain beyond the span.
        StreamFrame(false, StreamMode.Snapshot, 0);
        var reset = Capture("reset");
        StreamFrame(true, StreamMode.Utf8Delta, 0);
        CheckGeometry("short prefix", reset);
    }

    internal static void CheckStreams()
    {
        var scenes = new CostScenes();
        if (File.Exists(CaptionFont))
        {
            foreach (var scene in Enum.GetValues<Cold>())
            {
                var actual = scenes.FirstDraw(scene, true);
                var expected = scenes.FirstDraw(scene, false);
                CheckCold(scene, expected, actual);
                Console.WriteLine($"{scene} matched native geometry with {actual.Glyphs} newly loaded Han glyphs.");
            }
        }
        else Console.WriteLine("Cold Chinese glyph checks require HEXA_CJK_FONT or Microsoft YaHei.");

        var context = ImGui.CreateContext();
        try
        {
            OpenChat(requireFont: false);
            scenes.PrepareStream();
            scenes.VerifyStream();
            foreach (var mode in Enum.GetValues<StreamMode>())
            {
                const int samples = 1024;
                for (var i = -Steps; i < samples; i++)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    scenes.StreamFrame(true, mode, (i + Steps) % Steps);
                    if (i >= 0 && GC.GetAllocatedBytesForCurrentThread() != before)
                        throw new InvalidOperationException($"{mode} allocated on frame {i}.");
                }
                Console.WriteLine($"{mode} matched all prefixes. {samples} frames allocated 0 managed bytes.");
            }
        }
        finally { CloseChat(context); }
    }

    internal static void CheckCold(Cold scene, ColdSample expected, ColdSample actual)
    {
        if (actual.Glyphs == 0 || actual.Glyphs != expected.Glyphs)
            throw new InvalidOperationException($"Invalid {scene} glyph count.");
        for (var i = 0; i < expected.Frames.Length; i++)
            CompareGeometry(scene.ToString(), expected.Frames[i], actual.Frames[i]);
    }
}
