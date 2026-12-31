using System.Numerics;

using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.SDL3;
using Hexa.NET.SDL3;

using TedToolkit.Hexa.UI.Gallery;

using Backend = Hexa.NET.ImGui.Backends.SDL3;

var snapshot = args is ["--snapshot", var output] ? output : null;
Run(snapshot);

static unsafe void Run(string? snapshot)
{
    Check(SDL.Init((uint)SDLInitFlags.Video));
    var flags = SDLWindowFlags.Resizable | SDLWindowFlags.HighPixelDensity | SDLWindowFlags.Hidden;
    var window = SDL.CreateWindow("Hexa UI Gallery", 980, 640, (ulong)flags);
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
        var font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");
        if (File.Exists(font))
            io.Fonts.AddFontFromFileTTF(font, 17);
        var style = ImGui.GetStyle();
        style.FontSizeBase = 17;
        style.WindowPadding = new Vector2(22, 18);
        style.FramePadding = new Vector2(12, 7);
        style.ItemSpacing = new Vector2(10, 9);
        style.FrameRounding = 6;
        style.ChildRounding = 10;
        style.ScrollbarSize = 12;
        var scale = Math.Max(1, SDL.GetWindowDisplayScale(window));
        style.ScaleAllSizes(scale);
        style.FontScaleDpi = scale;

        var gallery = new Gallery();
        Hexa.NET.SDL3.SDLEvent e = default;
        var settle = 3;
        var minimized = false;
        for (var frame = 0; ; frame++)
        {
            var received = false;
            if (minimized || settle == 0)
            {
                received = SDL.WaitEventTimeout(ref e, minimized ? 1000 : io.WantTextInput ? 100 : 300);
                if (!received && (minimized || !io.WantTextInput))
                    continue;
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
                settle = 3;
            }

            if (minimized)
                continue;

            ImGuiImplSDL3.SDLRenderer3NewFrame();
            ImGuiImplSDL3.NewFrame();
            ImGui.NewFrame();
            gallery.Draw();
            ImGui.Render();
            SDL.RenderClear(renderer);
            ImGuiImplSDL3.SDLRenderer3RenderDrawData(ImGui.GetDrawData(), target);
            if (snapshot is not null && frame == 2)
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
                settle = 2;
            if (snapshot is null)
                SDL.Delay(12);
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
