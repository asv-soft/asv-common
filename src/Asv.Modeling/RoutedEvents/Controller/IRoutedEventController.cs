namespace Asv.Modeling;

/// <summary>
/// Handles any asynchronous routed event dispatched to a tree node.
/// </summary>
/// <typeparam name="T">The tree node type.</typeparam>
/// <param name="owner">The node currently handling the event.</param>
/// <param name="e">The routed event instance.</param>
/// <param name="cancel">A cancellation token for the handler.</param>
/// <returns>A <see cref="ValueTask"/> that completes when handling finishes.</returns>
public delegate ValueTask RoutedEventHandler<T>(
    T owner,
    AsyncRoutedEvent<T> e,
    CancellationToken cancel
)
    where T : ISupportRoutedEvents<T>;

/// <summary>
/// Handles a specific type of asynchronous routed event dispatched to a tree node.
/// </summary>
/// <typeparam name="T">The tree node type.</typeparam>
/// <typeparam name="TEvent">The routed event type.</typeparam>
/// <param name="owner">The node currently handling the event.</param>
/// <param name="e">The typed routed event instance.</param>
/// <param name="cancel">A cancellation token for the handler.</param>
/// <returns>A <see cref="ValueTask"/> that completes when handling finishes.</returns>
public delegate ValueTask RoutedEventHandler<in T, in TEvent>(
    T owner,
    TEvent e,
    CancellationToken cancel
)
    where T : ISupportRoutedEvents<T>
    where TEvent : AsyncRoutedEvent<T>;

/// <summary>
/// Manages routed event subscriptions and propagation for a single tree node.
/// </summary>
/// <typeparam name="TBase">The tree node type.</typeparam>
public interface IRoutedEventController<TBase>
    where TBase : ISupportRoutedEvents<TBase>
{
    /// <summary>
    /// Gets the node that owns this event controller.
    /// </summary>
    TBase Owner { get; }

    /// <summary>
    /// Invokes local handlers sequentially and propagates <paramref name="routedEvent"/> according to its <see cref="RoutingStrategy"/>.
    /// </summary>
    /// <param name="routedEvent">The routed event to dispatch.</param>
    /// <param name="cancel">A cancellation token for the dispatch operation.</param>
    /// <returns>A <see cref="ValueTask"/> that completes when handling and propagation finish.</returns>
    ValueTask Rise(AsyncRoutedEvent<TBase> routedEvent, CancellationToken cancel = default);

    /// <summary>
    /// Registers an asynchronous handler without event-type filtering for unhandled routed events reaching <see cref="Owner"/>.
    /// </summary>
    /// <param name="handler">The handler callback.</param>
    /// <returns>A disposable subscription that unregisters the handler when disposed.</returns>
    IDisposable Catch(RoutedEventHandler<TBase> handler);

    /// <summary>
    /// Registers an asynchronous handler for routed events of type <typeparamref name="TEvent"/>.
    /// </summary>
    /// <typeparam name="TEvent">The routed event type to handle.</typeparam>
    /// <param name="handler">The handler callback.</param>
    /// <returns>A disposable subscription that unregisters the handler when disposed.</returns>
    IDisposable Catch<TEvent>(RoutedEventHandler<TBase, TEvent> handler)
        where TEvent : AsyncRoutedEvent<TBase>;

    /// <summary>
    /// Registers a synchronous handler for routed events of type <typeparamref name="TEvent"/>.
    /// </summary>
    /// <typeparam name="TEvent">The routed event type to handle.</typeparam>
    /// <param name="handler">The synchronous handler callback.</param>
    /// <returns>A disposable subscription that unregisters the handler when disposed.</returns>
    IDisposable Catch<TEvent>(Action<TEvent> handler)
        where TEvent : AsyncRoutedEvent<TBase>;
}
