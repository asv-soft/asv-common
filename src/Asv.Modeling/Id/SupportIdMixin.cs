namespace Asv.Modeling;

/// <summary>
/// Provides helper methods for building identifier paths along a parent-child tree.
/// </summary>
public static class SupportIdMixin
{
    /// <summary>
    /// Returns the sequence of identifiers from the topmost root down to <paramref name="src"/>.
    /// </summary>
    /// <typeparam name="T">The tree node type supporting parent access and identifiers.</typeparam>
    /// <typeparam name="TId">The identifier type.</typeparam>
    /// <param name="src">The target node.</param>
    /// <returns>An ordered sequence of identifiers starting at the root and ending with <paramref name="src"/>.</returns>
    public static IEnumerable<TId> GetPathFromRoot<T, TId>(this T src)
        where T : ISupportParent<T>, ISupportId<TId>
    {
        var current = src;
        var stack = new Stack<TId>();

        while (current != null)
        {
            stack.Push(current.Id);
            current = current.Parent;
        }

        return stack;
    }

    /// <summary>
    /// Returns the sequence of identifiers from <paramref name="parent"/> (exclusive) down to <paramref name="src"/>.
    /// </summary>
    /// <typeparam name="T">The tree node type supporting parent access and identifiers.</typeparam>
    /// <typeparam name="TId">The identifier type.</typeparam>
    /// <param name="src">The target node.</param>
    /// <param name="parent">The ancestor node to compute the relative path from.</param>
    /// <returns>
    /// An empty sequence when <paramref name="src"/> equals <paramref name="parent"/>; otherwise the
    /// identifiers from the direct child of <paramref name="parent"/> down to <paramref name="src"/>.
    /// </returns>
    /// <exception cref="Exception"><paramref name="parent"/> is not found in the ancestor chain of <paramref name="src"/>.</exception>
    public static IEnumerable<TId> GetPathFrom<T, TId>(this T src, T parent)
        where T : ISupportParent<T>, ISupportId<TId>
    {
        if (src.Equals(parent))
        {
            return [];
        }
        var current = src;
        var stack = new Stack<TId>();

        while (!current.Equals(parent))
        {
            stack.Push(current.Id);
            if (current.Parent == null)
            {
                throw new Exception("Parent not found");
            }
            current = current.Parent;
        }

        return stack;
    }
}
