namespace Asv.Modeling;

/// <summary>
/// Bubble routed event that requests navigation to a target <see cref="NavPath"/>.
/// </summary>
/// <typeparam name="TBase">The routed event node type.</typeparam>
/// <param name="sender">The node that raised the navigation request.</param>
/// <param name="path">The target root-inclusive navigation path.</param>
public class NavigateEvent<TBase>(TBase sender, NavPath path)
    : AsyncRoutedEvent<TBase>(sender, RoutingStrategy.Bubble)
    where TBase : ISupportRoutedEvents<TBase>
{
    /// <summary>
    /// Gets the requested navigation path.
    /// </summary>
    public NavPath Path => path;
}
