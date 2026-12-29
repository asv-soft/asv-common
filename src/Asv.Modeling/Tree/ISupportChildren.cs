namespace Asv.Modeling;

/// <summary>
/// Exposes the direct child nodes of an object in a tree.
/// </summary>
/// <typeparam name="T">The tree node type.</typeparam>
public interface ISupportChildren<out T>
    where T : ISupportChildren<T>
{
    /// <summary>
    /// Returns the direct children of this node.
    /// </summary>
    /// <returns>An enumeration of direct child nodes.</returns>
    IEnumerable<T> GetChildren();
}
