namespace Asv.Modeling;

/// <summary>
/// Exposes the parent reference of an object in a tree.
/// </summary>
/// <typeparam name="TBase">The tree node type.</typeparam>
public interface ISupportParent<out TBase>
    where TBase : ISupportParent<TBase>
{
    /// <summary>
    /// Gets the current parent node, or <see langword="null"/> if this node is a root or detached.
    /// </summary>
    TBase? Parent { get; }
}
