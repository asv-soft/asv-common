namespace Asv.Modeling;

/// <summary>
/// Specifies how a routed event propagates through a tree.
/// </summary>
public enum RoutingStrategy
{
    /// <summary>
    /// Invokes handlers on the current node and then walks up the parent chain toward the root.
    /// </summary>
    Bubble,

    /// <summary>
    /// Invokes handlers on the current node and then walks depth-first through its descendants.
    /// </summary>
    Tunnel,

    /// <summary>
    /// Invokes handlers only on the current node without propagating to relatives.
    /// </summary>
    Direct,
}

/// <summary>
/// Base class for asynchronous events routed through an <see cref="ISupportRoutedEvents{TBase}"/> tree.
/// </summary>
/// <typeparam name="T">The tree node type.</typeparam>
/// <param name="sender">The node that originally created and raised the event.</param>
/// <param name="strategy">The routing strategy controlling event propagation.</param>
public abstract class AsyncRoutedEvent<T>(T sender, RoutingStrategy strategy)
    where T : ISupportRoutedEvents<T>
{
    /// <summary>
    /// Gets the routing strategy for this event.
    /// </summary>
    public RoutingStrategy Strategy => strategy;

    /// <summary>
    /// Gets the node that originally raised this event.
    /// </summary>
    public T Sender => sender;

    /// <summary>
    /// Gets or sets a value indicating whether the event has been handled.
    /// Setting this to <see langword="true"/> stops remaining handlers on the current node and halts further routing.
    /// </summary>
    public bool IsHandled { get; set; }
}
