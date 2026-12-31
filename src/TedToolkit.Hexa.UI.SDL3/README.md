# TedToolkit.Hexa.UI.SDL3

An optional SDL3 desktop window and demand-driven event loop for Hexa.NET.ImGui.

Derive from `DesktopWindow`, configure fonts before startup and implement
`Draw()`. Return true while animating. Call `RequestFrame()` from a worker
after posting application data to the UI thread. Call `Run` from the main
thread. The host owns the SDL video session and ImGui context for a single
window. Existing applications can keep their own host and use UI directly.

The host installs a UI action session before `Ready()`. Async completion
requests a frame even when idle. Shutdown disconnects the wake signal and
requests cancellation from token-aware handlers without blocking for I/O.

See the [Gallery host](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/samples/TedToolkit.Hexa.UI.Gallery/Program.cs).

For shared GPU textures, use the optional [viewport host](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md).
Ordinary desktop windows keep their default renderer and software snapshots.
