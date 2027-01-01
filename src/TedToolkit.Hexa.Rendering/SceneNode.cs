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
    internal readonly uint Generation;

    internal SceneNode(Scene scene, int index, uint generation)
    {
        Owner = scene;
        Index = index;
        Generation = generation;
    }

    private Scene Scene => IsAlive ? Owner! : throw Retired();
    private static InvalidOperationException Retired() => new("Retired scene node.");

    /// <summary>Whether the original occurrence still exists.</summary>
    public bool IsAlive => Owner?.Alive(this) == true;
    /// <summary>Parent group or object. Root nodes have no parent.</summary>
    public SceneNode? Parent => Scene.Handle(Scene.Data(Index).Parent);
    /// <summary>Local visibility, retained when ancestors hide.</summary>
    public bool Visible
    {
        get => Scene.Content(Index).Visible;
        set => Scene.SetVisible(Index, value);
    }
    /// <summary>Visibility including ancestors.</summary>
    public bool IsVisible => Scene.Resolved(Index).Shown;
    /// <summary>Local pose. Assigning a new value invalidates the subtree.</summary>
    public Transform Transform
    {
        get => Scene.Local(Index);
        set => SetPose(value);
    }
    /// <summary>Current object-to-world matrix.</summary>
    public Matrix4x4 WorldMatrix
    {
        get
        {
            var scene = Scene;
            scene.Resolve();
            return scene.World(Index);
        }
    }
    /// <summary>Borrowed geometry. Groups have no mesh.</summary>
    public Mesh? Mesh
    {
        get => Scene.Content(Index).Mesh;
        set => Scene.Replace(Index, value);
    }
    /// <summary>Choose how this occurrence participates in ray queries.</summary>
    public PickMode Picking
    {
        get => Scene.Content(Index).Picking;
        set => Scene.Content(Index).Picking = value;
    }
    /// <summary>Material for this occurrence.</summary>
    public Material Material
    {
        get => Scene.Surface(Index);
        set => SetSurface(value);
    }
    /// <summary>Translation relative to the parent.</summary>
    public Vector3 Position
    {
        get => Scene.Data(Index).Position;
        set => (Owner ?? throw Retired()).SetPosition(Index, Generation, value);
    }
    /// <summary>Orientation relative to the parent.</summary>
    public Quaternion Rotation
    {
        get => Transform.Rotation;
        set => Transform = Transform with { Rotation = value };
    }
    /// <summary>Scale along local axes.</summary>
    public Vector3 Scale
    {
        get => Transform.Scale;
        set => Transform = Transform with { Scale = value };
    }

    internal void SetPose(in Transform value) => Scene.SetPose(Index, value);
    internal void SetSurface(in Material value) => Scene.SetMaterial(Index, value);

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

/// <summary>Fluent setup on the same persistent occurrence. Property writes use the same setters.</summary>
public static class SceneNodeExtensions
{
    /// <summary>Set translation.</summary>
    public static SceneNode Position(this in SceneNode node, float x, float y, float z) => node.Position(new Vector3(x, y, z));
    /// <summary>Set translation.</summary>
    public static SceneNode Position(this in SceneNode node, Vector3 value) { node.Position = value; return node; }
    /// <summary>Set orientation.</summary>
    public static SceneNode Rotation(this in SceneNode node, Quaternion value) { node.Rotation = value; return node; }
    /// <summary>Set uniform scale.</summary>
    public static SceneNode Scale(this in SceneNode node, float value) => node.Scale(new Vector3(value));
    /// <summary>Set local scale.</summary>
    public static SceneNode Scale(this in SceneNode node, Vector3 value) { node.Scale = value; return node; }
    /// <summary>Set a complete local pose.</summary>
    public static SceneNode Transform(this in SceneNode node, scoped in Transform value) { node.SetPose(value); return node; }
    /// <summary>Set a material.</summary>
    public static SceneNode Material(this in SceneNode node, scoped in Material value) { node.SetSurface(value); return node; }
}
