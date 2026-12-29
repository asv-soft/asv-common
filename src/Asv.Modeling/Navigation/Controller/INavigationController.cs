using ObservableCollections;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Coordinates path-based navigation, current selection, and backward/forward history for a tree.
/// </summary>
/// <typeparam name="TBase">The navigable tree node type.</typeparam>
public interface INavigationController<TBase>
{
    /// <summary>
    /// Gets the observable collection representing the backward navigation history.
    /// </summary>
    IObservableCollection<NavPath> BackwardStack { get; }

    /// <summary>
    /// Navigates to the previous item in the backward navigation stack.
    /// </summary>
    /// <param name="cancel">The token used to cancel the operation.</param>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
    ValueTask BackwardAsync(CancellationToken cancel = default);

    /// <summary>
    /// Gets the <see cref="ReactiveCommand"/> that triggers backward navigation.
    /// </summary>
    ReactiveCommand Backward { get; }

    /// <summary>
    /// Gets the observable collection representing the forward navigation history.
    /// </summary>
    IObservableCollection<NavPath> ForwardStack { get; }

    /// <summary>
    /// Navigates to the next item in the forward navigation stack.
    /// </summary>
    /// <param name="cancel">The token used to cancel the operation.</param>
    /// <returns>A <see cref="ValueTask"/> representing an asynchronous operation.</returns>
    ValueTask ForwardAsync(CancellationToken cancel = default);

    /// <summary>
    /// Gets the <see cref="ReactiveCommand"/> that triggers forward navigation.
    /// </summary>
    ReactiveCommand Forward { get; }

    /// <summary>
    /// Gets the currently selected node.
    /// </summary>
    ReadOnlyReactiveProperty<TBase?> SelectedControl { get; }

    /// <summary>
    /// Gets the <see cref="NavPath"/> of the currently selected node.
    /// </summary>
    ReadOnlyReactiveProperty<NavPath> SelectedPath { get; }

    /// <summary>
    /// Resolves and selects the node at the specified root-inclusive <paramref name="navPath"/>
    /// without modifying <see cref="BackwardStack"/> or <see cref="ForwardStack"/>.
    /// Calls <see cref="ISupportFocus.Focus"/> when the resolved node implements <see cref="ISupportFocus"/>.
    /// </summary>
    /// <param name="navPath">The root-inclusive navigation path whose first segment must match the root node's ID.</param>
    /// <param name="cancel">A cancellation token for the navigation operation.</param>
    /// <returns>The resolved and selected target node.</returns>
    ValueTask<TBase> GoTo(NavPath navPath, CancellationToken cancel = default);

    /// <summary>
    /// Updates the current selection and <see cref="SelectedPath"/> directly without routing or changing history stacks.
    /// Passing <see langword="null"/> is a no-op.
    /// </summary>
    /// <param name="viewModel">The node to mark as currently selected.</param>
    void ForceSelect(TBase? viewModel);
}
