namespace Asv.Modeling;

/// <summary>
/// Aggregates validation for a node and propagates its state to the parent.
/// </summary>
/// <remarks>
/// The owner disposes the controller. Completion of the parent change stream leaves
/// local validation and any existing parent registration active.
/// When a node moves directly between parents, the new parent starts tracking it before
/// the old parent stops. If the subtree stays invalid and both paths propagate to a shared
/// ancestor, that ancestor stays invalid throughout a move made outside a validation update.
/// Moving a node from an <see cref="IValidationGroup.IsValid"/> callback can briefly make
/// the ancestor report success. Defer the move until the update finishes.
/// Complete controller initialization and each parent change before moving the node again.
/// Reparenting from a callback during either operation is unsupported. Validation sources
/// may still change synchronously as described by <see cref="IValidationGroup"/>.
/// </remarks>
public interface IValidationController : IValidationGroup
{
    /// <summary>
    /// Permanently disconnects this node from current and future parents while
    /// continuing to track local sources and descendants.
    /// </summary>
    void StopPropagation();
}
