using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Ray behavior of a tracked occurrence with CPU mesh data.</summary>
public enum PickMode
{
    /// <summary>Return triangle hits.</summary>
    Select,
    /// <summary>Block geometry behind this object without returning a hit.</summary>
    Occlude,
    /// <summary>Allow rays to pass through this object.</summary>
    Ignore,
}

/// <summary>A persistent occurrence. Copies address the same slot until removal.</summary>
public readonly struct SceneNode : IEquatable<SceneNode>
{
    internal readonly Scene? Owner;
    internal readonly int Index;
    internal readonly long Generation;

    internal SceneNode(Scene scene, int index, long generation)
    {
        Owner = scene;
        Index = index;
        Generation = generation;
    }

    private Scene Scene => IsAlive ? Owner! : throw new InvalidOperationException("Retired scene node.");

    /// <summary>Whether the original occurrence still exists.</summary>
    public bool IsAlive => Owner?.Alive(this) == true;
    /// <summary>Parent group or object. Root nodes have no parent.</summary>
    public SceneNode? Parent => Scene.Handle(Scene.Data(Index).Parent);
    /// <summary>Local visibility, retained when ancestors hide.</summary>
    public bool Visible
    {
        get => Scene.Data(Index).Visible;
        set => Scene.SetVisible(Index, value);
    }
    /// <summary>Visibility including ancestors.</summary>
    public bool IsVisible => Scene.Resolved(Index).Shown;
    /// <summary>Local pose. Assigning a new value invalidates the subtree.</summary>
    public Transform Local
    {
        get => Scene.Data(Index).Local;
        set => Scene.SetPose(Index, value);
    }
    /// <summary>Current object-to-world matrix.</summary>
    public Matrix4x4 WorldMatrix => Scene.Resolved(Index).World;
    /// <summary>Borrowed geometry. Groups have no mesh.</summary>
    public Mesh? Mesh
    {
        get => Scene.Data(Index).Mesh;
        set => Scene.Replace(Index, value);
    }
    /// <summary>Choose how this occurrence participates in ray queries.</summary>
    public PickMode Picking
    {
        get => Scene.Data(Index).Picking;
        set => Scene.Data(Index).Picking = value;
    }
    /// <summary>Material for this occurrence.</summary>
    public Material Surface
    {
        get => Scene.Data(Index).Surface;
        set => Scene.Data(Index).Surface = value;
    }
    /// <summary>Move this object relative to its parent.</summary>
    public SceneNode At(float x, float y, float z)
    {
        Local = Local with { Position = new(x, y, z) };
        return this;
    }
    /// <summary>Set the surface and continue configuring this node.</summary>
    public SceneNode Material(scoped in Material value)
    {
        Surface = value;
        return this;
    }
    /// <summary>Add a mesh below this node.</summary>
    public SceneNode Add(Mesh mesh) => Scene.Create(Index, mesh ?? throw new ArgumentNullException(nameof(mesh)));
    /// <summary>Add a transform-only child.</summary>
    public SceneNode Group() => Scene.Create(Index, null);
    /// <summary>Change parent. Null attaches to the scene root.</summary>
    public void Reparent(SceneNode? parent, bool keepWorld = false) => Scene.Move(Index, parent, keepWorld);
    /// <summary>Retire this occurrence and its children without releasing the mesh.</summary>
    public void Remove() => Scene.Remove(Index);
    /// <inheritdoc/>
    public bool Equals(SceneNode other) => Owner == other.Owner && Index == other.Index && Generation == other.Generation;
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SceneNode other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Owner, Index, Generation);
    /// <summary>Compare occurrence identities.</summary>
    public static bool operator ==(SceneNode a, SceneNode b) => a.Equals(b);
    /// <summary>Compare occurrence identities.</summary>
    public static bool operator !=(SceneNode a, SceneNode b) => !a.Equals(b);
}
