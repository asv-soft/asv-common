using R3;

namespace Asv.Modeling;

/// <summary>
/// Extends <see cref="ISupportParent{TBase}"/> with mutable parent assignment and change notifications.
/// </summary>
/// <typeparam name="TBase">The tree node type.</typeparam>
public interface ISupportParentChange<TBase> : ISupportParent<TBase>
    where TBase : ISupportParent<TBase>
{
    /// <summary>
    /// Assigns a new parent node and publishes the change on <see cref="ParentChanged"/>.
    /// </summary>
    /// <param name="parent">The new parent node, or <see langword="null"/> to detach the node.</param>
    void SetParent(TBase? parent);

    /// <summary>
    /// Gets an observable sequence that publishes each updated parent reference.
    /// </summary>
    Observable<TBase?> ParentChanged { get; }
}
