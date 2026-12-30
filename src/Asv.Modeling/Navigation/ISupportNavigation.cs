namespace Asv.Modeling;

/// <summary>
/// Marks a tree node as addressable by <see cref="NavId"/> and capable of resolving direct children.
/// </summary>
/// <typeparam name="TBase">The navigable tree node type.</typeparam>
public interface ISupportNavigation<TBase> : ISupportId<NavId>
{
    /// <summary>
    /// Resolves a direct child node matching <paramref name="id"/>.
    /// </summary>
    /// <param name="id">The identifier of the direct child to navigate to.</param>
    /// <param name="cancel">A cancellation token for the navigation operation.</param>
    /// <returns>A <see cref="ValueTask{TResult}"/> that resolves to the matching child node.</returns>
    ValueTask<TBase> Navigate(NavId id, CancellationToken cancel = default);
}
