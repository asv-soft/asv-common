namespace Asv.Modeling;

/// <summary>
/// Exposes a navigation controller on the root of a navigable tree.
/// </summary>
/// <typeparam name="TBase">The navigable tree node type.</typeparam>
public interface INavigationRoot<TBase>
{
    /// <summary>
    /// Gets the navigation controller managing selection and navigation history for the tree.
    /// </summary>
    INavigationController<TBase> Navigation { get; }
}
