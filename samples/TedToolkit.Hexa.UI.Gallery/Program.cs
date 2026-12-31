using System.Numerics;

using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.SDL3;
using Hexa.NET.SDL3;

using TedToolkit.Hexa.UI.Gallery;

using Backend = Hexa.NET.ImGui.Backends.SDL3;

var styled = args is ["--styled", ..];
var options = styled ? args.AsSpan(1) : args.AsSpan();
Run(options switch
{
    [] => null,
    ["--snapshot", var path] => path,
    _ => throw new ArgumentException("Usage: [--styled] [--snapshot path.png]"),
}, styled);

static unsafe void Run(string? snapshot, bool styled)
{
    const int WindowWidth = 980;
    const int WindowHeight = 640;
    const int SettleFrames = 3;
    const int CaretPollMs = 100;
    const int ActiveFrameDelayMs = 12;

    Check(SDL.Init((uint)SDLInitFlags.Video));
    var flags = SDLWindowFlags.Resizable | SDLWindowFlags.HighPixelDensity | SDLWindowFlags.Hidden;
    var window = SDL.CreateWindow("Hexa UI Gallery", WindowWidth, WindowHeight, (ulong)flags);
    Hexa.NET.SDL3.SDLRendererPtr renderer = default;
    var context = ImGui.CreateContext();
    var platformReady = false;
    var rendererReady = false;
    try
    {
        Check(!window.IsNull);
        renderer = snapshot is null ? SDL.CreateRenderer(window, (byte*)null) : SDL.CreateRenderer(window, "software");
        Check(!renderer.IsNull);
        var target = (Backend.SDLRenderer*)renderer.Handle;
        ImGuiImplSDL3.SetCurrentContext(context);
        platformReady = ImGuiImplSDL3.InitForSDLRenderer((Backend.SDLWindow*)window.Handle, target);
        Check(platformReady);
        rendererReady = ImGuiImplSDL3.SDLRenderer3Init(target);
        Check(rendererReady);

        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
        var theme = styled ? GalleryTheme.Load() : null;
        theme?.Apply();
        var scale = Math.Max(1, SDL.GetWindowDisplayScale(window));
        ImGui.GetStyle().ScaleAllSizes(scale);
        ImGui.GetStyle().FontScaleDpi = scale;

        var gallery = new Gallery(styled);
        Hexa.NET.SDL3.SDLEvent e = default;
        var settle = SettleFrames;
        var minimized = false;
        for (var frame = 0; ; frame++)
        {
            var received = false;
            if (minimized || settle == 0)
            {
                received = !minimized && io.WantTextInput
                    ? SDL.WaitEventTimeout(ref e, CaretPollMs)
                    : SDL.WaitEvent(ref e);
            }

            while (received || SDL.PollEvent(ref e))
            {
                received = false;
                var kind = (SDLEventType)e.Type;
                if (kind is SDLEventType.Quit or SDLEventType.WindowCloseRequested or SDLEventType.Terminating)
                    return;
                if (kind == SDLEventType.WindowMinimized)
                    minimized = true;
                if (kind is SDLEventType.WindowRestored or SDLEventType.WindowMaximized)
                    minimized = false;

                ImGuiImplSDL3.ProcessEvent((Backend.SDLEvent*)&e);
                settle = SettleFrames;
            }

            if (minimized)
                continue;

            ImGuiImplSDL3.SDLRenderer3NewFrame();
            ImGuiImplSDL3.NewFrame();
            ImGui.NewFrame();
            var light = gallery.Light;
            gallery.Draw();
            if (light != gallery.Light)
                GalleryTheme.SetColors(gallery.Light, theme);
            ImGui.Render();
            SDL.RenderClear(renderer);
            ImGuiImplSDL3.SDLRenderer3RenderDrawData(ImGui.GetDrawData(), target);
            if (snapshot is not null && frame == SettleFrames - 1)
            {
                var surface = SDL.RenderReadPixels(renderer, default);
                Check(!surface.IsNull);
                try
                {
                    Check(SDL.SavePNG(surface, snapshot));
                }
                finally
                {
                    SDL.DestroySurface(surface);
                }
                return;
            }

            SDL.RenderPresent(renderer);
            if (frame == 0 && snapshot is null)
                Check(SDL.ShowWindow(window));
            settle = Math.Max(0, settle - 1);
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
                settle = SettleFrames;
            if (snapshot is null)
                SDL.Delay(ActiveFrameDelayMs);
        }
    }
    finally
    {
        if (rendererReady)
            ImGuiImplSDL3.SDLRenderer3Shutdown();
        if (platformReady)
            ImGuiImplSDL3.Shutdown();
        ImGui.DestroyContext(context);
        if (!renderer.IsNull)
            SDL.DestroyRenderer(renderer);
        if (!window.IsNull)
            SDL.DestroyWindow(window);
        SDL.Quit();
    }
}

static void Check(bool ok)
{
    if (!ok)
        throw new InvalidOperationException(SDL.GetErrorS());
}
