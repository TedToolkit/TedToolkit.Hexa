using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Time-based interpolation using the current ImGui context clock.</summary>
public struct Transition
{
    private double _start;
    private double _seconds;

    /// <summary>Starts or restarts the animation in the current frame.</summary>
    public void Start(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        _start = ImGui.GetTime();
        _seconds = duration.TotalSeconds;
    }

    /// <summary>Normalized progress. A transition that has never started is complete.</summary>
    public readonly float Progress => _seconds == 0 ? 1 : (float)Math.Clamp((ImGui.GetTime() - _start) / _seconds, 0, 1);

    /// <summary>Whether the host should schedule another frame.</summary>
    public readonly bool Running => Progress < 1;

    /// <summary>Fades in a page while preserving the host's alpha.</summary>
    public readonly ImGuiRaii.StyleVarDisposable1 FadeIn() =>
        ImGuiRaii.StyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Progress);
}

/// <summary>One reusable, non-interactive notification in the main viewport.</summary>
public sealed class Toast(string id)
{
    private Transition _life;
    private string? _message;

    /// <summary>Replaces the current message and starts its lifetime.</summary>
    public void Show(string message, TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrEmpty(message);
        _life.Start(duration);
        _message = message;
    }

    /// <summary>Draws while active and reports whether the host should redraw.</summary>
    public bool Draw()
    {
        if (_message is null || !_life.Running)
        {
            _message = null;
            return false;
        }
        var viewport = ImGui.GetMainViewport();
        var style = ImGui.GetStyle();
        ImGui.SetNextWindowPos(viewport.WorkPos + viewport.WorkSize - style.WindowPadding, ImGuiCond.Always, Vector2.One);
        using var alpha = ImGuiRaii.StyleVar(ImGuiStyleVar.Alpha, style.Alpha * (1 - _life.Progress));
        using var window = ImGuiRaii.Window(id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoFocusOnAppearing);
        if (window)
            ImGui.TextUnformatted(_message);
        return true;
    }
}
