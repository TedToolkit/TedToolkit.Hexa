using System.Numerics;

namespace TedToolkit.Hexa.UI;

/// <summary>Persistent value shared by a view and its native editors. Create once on the view.</summary>
public sealed class UiState<T>(T value)
{
    /// <summary>The current application value, updated on native submission.</summary>
    public T Value { get; set; } = value;
}

/// <summary>A persistent, automatically measured view with instance-scoped native identity.</summary>
public abstract class LayoutComponent
{
    private static int _next;
    internal static int NextIdentity() => Interlocked.Increment(ref _next);
    internal readonly int Identity = NextIdentity();

    /// <summary>Declare controls and child views in a fresh column once per mount.</summary>
    public abstract void Compose(Layout content);

    /// <summary>Handle results after the full root has submitted, children before parents.</summary>
    public virtual void OnDrawn(Layout content) { }
}

/// <summary>A reusable, non-interactive background for a container.</summary>
public abstract class LayoutSurface
{
    /// <summary>Inset on each side in current ImGui pixels.</summary>
    public abstract Vector2 Padding { get; }

    /// <summary>Paint at the given screen position without moving the cursor or submitting items.</summary>
    public abstract void Paint(Vector2 origin, Vector2 size);
}

public readonly ref partial struct Ui
{
    /// <summary>Compose and draw a persistent view once in the current window.</summary>
    public Vector2 Draw(LayoutComponent component, float? width = null)
    {
        var root = Column().Draw();
        root.Add(component);
        return root.Submit(width);
    }
}
