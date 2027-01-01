using Hexa.NET.ImGui;
using ImGuiImplSDL3 = Hexa.NET.ImGui.Backends.SDL3.ImGuiImplSDL3;
using Hexa.NET.SDL3;

using Backend = Hexa.NET.ImGui.Backends.SDL3;

namespace TedToolkit.Hexa.UI.SDL3;

/// <summary>A single SDL desktop session on the calling thread. Owns ImGui and the renderer.</summary>
public abstract class DesktopWindow
{
    private const int SettleFrames = 3;
    private const int CaretPollMs = 100;
    private const int WakeFallbackMs = 1000;
    private const int ActiveFrameDelayMs = 12;
    private readonly object _gate = new();
    private uint _wake;
    private volatile bool _pending;

    /// <summary>Coalesces worker requests. Post the data to the UI thread before waking it.</summary>
    public void RequestFrame()
    {
        lock (_gate)
        {
            if (_wake == 0 || _pending)
                return;
            _pending = true;
            var wake = new SDLEvent { Type = _wake };
            // The bounded idle wait observes pending work even if SDL's queue is full.
            SDL.PushEvent(ref wake);
        }
    }

    /// <summary>Installs host fonts and style before applying the window scale.</summary>
    protected virtual void Configure() { }

    /// <summary>Initializes persistent views after scaling and wake event registration.</summary>
    protected virtual void Ready() { }

    /// <summary>Draws a frame. Return true to schedule another frame for animation.</summary>
    protected abstract bool Draw();

    /// <summary>Create the renderer used for presentation and ImGui texture handles.</summary>
    protected virtual unsafe SDLRendererPtr CreateRenderer(SDLWindowPtr window, bool snapshot) =>
        snapshot ? SDL.CreateRenderer(window, "software") : SDL.CreateRenderer(window, (byte*)null);

    /// <summary>Release the renderer after ImGui has finished consuming its textures.</summary>
    protected virtual void DestroyRenderer(SDLRendererPtr renderer) => SDL.DestroyRenderer(renderer);

    /// <summary>Runs the desktop session or captures a hidden snapshot.</summary>
    public unsafe void Run(string title, int width, int height, string? snapshot = null)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        Check(SDL.Init((uint)SDLInitFlags.Video));
        var flags = SDLWindowFlags.Resizable | SDLWindowFlags.HighPixelDensity | SDLWindowFlags.Hidden;
        var window = SDL.CreateWindow(title, width, height, (ulong)flags);
        global::Hexa.NET.SDL3.SDLRendererPtr renderer = default;
        var context = ImGui.CreateContext();
        var platformReady = false;
        var rendererReady = false;
        try
        {
            Check(!window.IsNull);
            renderer = CreateRenderer(window, snapshot is not null);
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
            Configure();
            var scale = Math.Max(1, SDL.GetWindowDisplayScale(window));
            ImGui.GetStyle().ScaleAllSizes(scale);
            ImGui.GetStyle().FontScaleDpi = scale;

            lock (_gate)
            {
                _wake = SDL.RegisterEvents(1);
                Check(_wake != 0);
            }
            using var actions = new UiActionHost(RequestFrame);
            Ready();
            global::Hexa.NET.SDL3.SDLEvent e = default;
            var settle = SettleFrames;
            var minimized = false;
            for (var frame = 0; ; frame++)
            {
                var received = false;
                if ((minimized || settle == 0) && !_pending)
                {
                    var caret = !minimized && io.WantTextInput;
                    received = SDL.WaitEventTimeout(ref e, caret ? CaretPollMs : WakeFallbackMs);
                    if (!received && !caret && !_pending)
                        continue;
                }

                _pending = false;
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

                    if (e.Type != _wake)
                        ImGuiImplSDL3.ProcessEvent((Backend.SDLEvent*)&e);
                    settle = SettleFrames;
                }

                if (minimized)
                    continue;

                ImGuiImplSDL3.SDLRenderer3NewFrame();
                ImGuiImplSDL3.NewFrame();
                ImGui.NewFrame();
                var animating = Draw();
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
                if (animating || ImGui.IsMouseDown(ImGuiMouseButton.Left))
                    settle = SettleFrames;
                if (snapshot is null && settle > 0)
                    SDL.Delay(ActiveFrameDelayMs);
            }
        }
        finally
        {
            lock (_gate)
            {
                _wake = 0;
                _pending = false;
            }
            if (rendererReady)
                ImGuiImplSDL3.SDLRenderer3Shutdown();
            if (platformReady)
                ImGuiImplSDL3.Shutdown();
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
            if (!renderer.IsNull)
                DestroyRenderer(renderer);
            if (!window.IsNull)
                SDL.DestroyWindow(window);
            SDL.Quit();
        }
    }

    private static void Check(bool ok)
    {
        if (!ok)
            throw new InvalidOperationException(SDL.GetErrorS());
    }
}
