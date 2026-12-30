namespace Asv.Modeling;

/// <summary>
/// Marks a tree node as capable of raising and handling asynchronous routed events.
/// </summary>
/// <typeparam name="TBase">The tree node type.</typeparam>
public interface ISupportRoutedEvents<TBase> : ISupportParent<TBase>, ISupportChildren<TBase>
    where TBase : ISupportRoutedEvents<TBase>
{
    /// <summary>
    /// Gets the routed event controller for this node.
    /// </summary>
    IRoutedEventController<TBase> Events { get; }
}
