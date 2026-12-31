# TedToolkit.Hexa.UI.Motion

Easing, retargetable motion, page transitions and timed notifications for TedToolkit.Hexa.UI.

Use `using TedToolkit.Hexa.UI.Motion;` to keep a `Transition`, `AnimatedFloat`
or `Toast` on a persistent view. Start on a state change and sample during
Draw. Return the running state to a demand-driven host. Zero duration snaps
to the end. The package has no dependency on SDL3.

```csharp
private AnimatedFloat _opacity = new(1);
private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(180);

public float SampleOpacity(bool visible, bool reduceMotion)
{
    var duration = reduceMotion ? TimeSpan.Zero : FadeDuration;
    return _opacity.MoveTo(visible ? 1 : 0, duration, Easing.EaseInOut);
}
```

Changing the target during the fade continues from the current value.
Use `_opacity.Running` to request the next frame. For a page transition,
start a `Transition` once on navigation and scope `using var fade = transition.FadeIn();`
around the page content.
