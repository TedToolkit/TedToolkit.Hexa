using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI.Motion;

/// <summary>Shape of a time-based transition.</summary>
public enum Easing
{
    /// <summary>Constant velocity.</summary>
    Linear,
    /// <summary>Quadratic acceleration.</summary>
    EaseIn,
    /// <summary>Quadratic deceleration.</summary>
    EaseOut,
    /// <summary>Smoothstep with zero velocity at both ends.</summary>
    EaseInOut,
}

/// <summary>Reversible interpolation driven by the current ImGui clock. Keep on the view.</summary>
public struct Transition
{
    private double _start;
    private double _seconds;
    private Easing _easing;
    private bool _reverse;

    /// <summary>Starts or restarts the animation. Zero duration completes immediately.</summary>
    public void Start(TimeSpan duration, Easing easing = Easing.Linear, TimeSpan delay = default, bool reverse = false)
    {
        if (duration.Ticks < 0) throw new ArgumentOutOfRangeException(nameof(duration));
        if (delay.Ticks < 0) throw new ArgumentOutOfRangeException(nameof(delay));
        _start = ImGui.GetTime() + delay.TotalSeconds;
        _seconds = duration.TotalSeconds;
        _easing = easing;
        _reverse = reverse;
    }

    private readonly float Fraction => _seconds == 0 ? 1 :
        (float)Math.Clamp((ImGui.GetTime() - _start) / _seconds, 0, 1);

    /// <summary>Normalized eased progress. Unstarted transitions are complete.</summary>
    public readonly float Progress
    {
        get
        {
            var t = Fraction;
            var value = _easing switch
            {
                Easing.EaseIn => t * t,
                Easing.EaseOut => t * (2 - t),
                Easing.EaseInOut => t * t * (3 - 2 * t),
                _ => t,
            };
            return _reverse ? 1 - value : value;
        }
    }

    /// <summary>Whether the host should schedule another frame.</summary>
    public readonly bool Running => Fraction < 1;

    /// <summary>Snap to the final state.</summary>
    public void Finish() => _seconds = 0;

    /// <summary>Interpolate a position or size.</summary>
    public readonly Vector2 Between(Vector2 from, Vector2 to) => Vector2.Lerp(from, to, Progress);

    /// <summary>Interpolate RGBA values.</summary>
    public readonly Vector4 Between(Vector4 from, Vector4 to) => Vector4.Lerp(from, to, Progress);

    /// <summary>Fades a page while preserving the host's alpha.</summary>
    public readonly ImGuiRaii.StyleVarDisposable1 FadeIn() =>
        ImGuiRaii.StyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Progress);
}

/// <summary>Retargets a scalar from its current displayed value without jumping or restarting every frame.</summary>
public struct AnimatedFloat(float initial)
{
    private float _from = initial;
    private float _target = initial;
    private Transition _transition;

    /// <summary>The value to display at the current ImGui time.</summary>
    public readonly float Value
    {
        get
        {
            var t = _transition.Progress;
            return (1 - t) * _from + t * _target;
        }
    }

    /// <summary>Whether more frames are needed.</summary>
    public readonly bool Running => _transition.Running;

    /// <summary>Call every frame. A changed target starts a new interpolation.</summary>
    public float MoveTo(float target, TimeSpan duration, Easing easing = Easing.EaseOut)
    {
        if (duration.Ticks < 0) throw new ArgumentOutOfRangeException(nameof(duration));
        if (!float.IsFinite(target))
            throw new ArgumentOutOfRangeException(nameof(target));
        if (duration == TimeSpan.Zero)
        {
            _from = _target = target;
            _transition.Finish();
        }
        else if (target != _target)
        {
            var current = Value;
            _transition.Start(duration, easing);
            _from = current;
            _target = target;
        }
        return Value;
    }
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

    /// <summary>Stops and forgets the current message immediately.</summary>
    public void Dismiss()
    {
        _life.Finish();
        _message = null;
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
