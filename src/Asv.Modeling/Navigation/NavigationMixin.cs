namespace Asv.Modeling;

/// <summary>
/// Provides extension methods for navigating <see cref="ISupportNavigation{TBase}"/> trees by path.
/// </summary>
public static class NavigationMixin
{
    /// <summary>
    /// Resolves a relative <see cref="NavPath"/> starting from <paramref name="src"/> by calling
    /// <see cref="ISupportNavigation{TBase}.Navigate"/> for each segment from index 0.
    /// </summary>
    /// <typeparam name="TBase">The navigable tree node type.</typeparam>
    /// <param name="src">The starting node.</param>
    /// <param name="path">The relative path to traverse (excluding <paramref name="src"/>'s own ID).</param>
    /// <param name="cancel">A cancellation token for the navigation operation.</param>
    /// <returns>
    /// <paramref name="src"/> when <paramref name="path"/> is empty; otherwise the node reached after traversing all segments.
    /// </returns>
    public static ValueTask<TBase> NavigateByPath<TBase>(
        this TBase src,
        NavPath path,
        CancellationToken cancel = default
    )
        where TBase : ISupportNavigation<TBase>
    {
        cancel.ThrowIfCancellationRequested();
        if (path.Count == 0)
        {
            return ValueTask.FromResult(src);
        }

        return NavigateByPathCore(src, path, cancel);
    }

    private static async ValueTask<TBase> NavigateByPathCore<TBase>(
        TBase current,
        NavPath path,
        CancellationToken cancel
    )
        where TBase : ISupportNavigation<TBase>
    {
        for (var i = 0; i < path.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            current = await current.Navigate(path[i], cancel).ConfigureAwait(false);
        }

        return current;
    }
}
