using R3;

namespace Asv.Modeling;

/// <summary>
/// Combines independent validation results. An empty group is valid.
/// </summary>
/// <remarks>
/// Perform registration, source notifications, and disposal sequentially on one thread.
/// Separate registrations update independently, even when they share a source.
/// Use one property registration to evaluate several conditions together.
/// When registering a source, the group waits for the source subscription to finish before
/// publishing any resulting change in validity.
/// If an existing subscriber changes a source or removes a registration during an <see cref="IsValid"/>
/// notification, the group finishes that notification before publishing any resulting change
/// in validity. Intermediate states may be skipped. Synchronous corrections must converge
/// on a stable state. Cyclic dependencies between rules are unsupported.
/// This ordering applies only to the group's own notifications. If a source can deliver
/// reentrant updates out of order, defer writes to it until it finishes notifying its observers.
/// </remarks>
public interface IValidationGroup : IDisposable
{
    /// <summary>
    /// Gets whether every registered source has reported success.
    /// </summary>
    /// <remarks>
    /// R3 delivers the current value before attaching the new subscriber. A correction made
    /// in this initial callback can change <c>IsValid.CurrentValue</c> without notifying
    /// that subscriber again. To observe both values, make the correction after
    /// <c>Subscribe</c> returns.
    /// </remarks>
    ReadOnlyReactiveProperty<bool> IsValid { get; }

    /// <summary>
    /// Installs an empty set of rules for a source. Reusing the same key instance
    /// replaces the previous registration in this group without forcing validation.
    /// If subscribing to the replacement throws, the previous rules stay detached.
    /// </summary>
    /// <param name="key">The source identity, compared by reference.</param>
    /// <param name="strategy">A strategy dedicated to this registration.</param>
    IValidationRegistration<T> RegisterFor<T>(object key, IValidationStrategy<T> strategy);

    /// <summary>
    /// Tracks a rule until its registration is disposed or the source completes,
    /// whether successfully or with a failure. A pending rule blocks validation.
    /// A recoverable error blocks validation until the source reports a valid result
    /// or its registration ends.
    /// </summary>
    /// <param name="isValid">
    /// Each value indicates whether the rule passes. To track errors on a boolean
    /// input independently of its value, use <see cref="ValidationMixin.ObserveValidity{T}"/>.
    /// </param>
    /// <returns>A registration that removes the source without disposing it.</returns>
    IDisposable AddRule(Observable<bool> isValid);
}
