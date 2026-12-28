using R3;

namespace Asv.Modeling;

/// <summary>
/// Extends <see cref="ValidationGroup"/> to combine local rules with descendant validity
/// and propagate the result to the current parent.
/// </summary>
/// <inheritdoc cref="IValidationController" path="/remarks"/>
/// <typeparam name="TBase">The common node type of the tree.</typeparam>
public sealed class ValidationController<TBase> : ValidationGroup, IValidationController
    where TBase : class, ISupportParentChange<TBase>, ISupportValidation
{
    private readonly SerialDisposable _parentRegistration = new();
    private readonly IDisposable _parentSubscription;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationController{TBase}"/> class
    /// and starts tracking the node's parent.
    /// </summary>
    /// <param name="owner">The node whose validation state this controller propagates.</param>
    public ValidationController(TBase owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _parentRegistration.AddTo(ref DisposableBag);

        _parentSubscription = owner
            .ParentChanged.Prepend(owner.Parent)
            .Select(parent => parent?.Validation)
            .DistinctUntilChanged(ReferenceEqualityComparer.Instance)
            .Subscribe(parent => _parentRegistration.Disposable = parent?.AddRule(IsValid))
            .AddTo(ref DisposableBag);
    }

    /// <inheritdoc />
    public void StopPropagation()
    {
        _parentSubscription.Dispose();
        _parentRegistration.Dispose();
    }
}
