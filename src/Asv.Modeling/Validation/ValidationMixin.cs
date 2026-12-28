using System.ComponentModel;
using Asv.Common;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Tracks validation rules and error sources in a validation group.
/// </summary>
public static class ValidationMixin
{
    #region RegisterFor

    /// <summary>
    /// Checks a reactive property on subsequent changes or explicit validation.
    /// Bindable properties use their native R3 validator, even through a read-only reference.
    /// For an existing data annotation context, use <see cref="ObserveValidity{T}"/> instead.
    /// </summary>
    public static IValidationRegistration<T> RegisterFor<T>(
        this IValidationGroup group,
        ReadOnlyReactiveProperty<T> property
    )
    {
        ArgumentNullException.ThrowIfNull(property);
        ObjectDisposedException.ThrowIf(
            property is ReactiveProperty<T> { IsCompletedOrDisposed: true },
            property
        );
        IValidationStrategy<T> strategy = property is BindableReactiveProperty<T> bindable
            ? new BindableValidationStrategy<T>(bindable)
            : new ValidationStrategy<T>(() => property.CurrentValue, property.AsUnitObservable());
        return group.RegisterFor(property, strategy);
    }

    /// <summary>
    /// Checks the underlying object on demand and on signals after subscription.
    /// Registering another source for the same object replaces the previous rules.
    /// </summary>
    public static IValidationRegistration<T> RegisterFor<T>(
        this IValidationGroup group,
        IValidationSource<T> source
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(source);
        var model = source.Source;
        return group.RegisterFor(
            model,
            new ValidationStrategy<T>(() => model, source.ValidationRequested)
        );
    }

    #endregion

    #region AddRule

    /// <summary>
    /// Appends a predicate that reports a generic validation error when it returns false.
    /// </summary>
    public static IValidationRegistration<T> AddRule<T>(
        this IValidationRegistration<T> registration,
        Func<T, bool> rule
    )
    {
        ArgumentNullException.ThrowIfNull(rule);
        return registration.AddRule(value =>
            rule(value) ? ValidationResult.Success : ValidationResult.FailAsUnknown
        );
    }

    /// <summary>
    /// Tracks a rule using the success status of each validation result.
    /// </summary>
    /// <param name="group">The group that includes the rule.</param>
    /// <param name="source">The stream of validation results.</param>
    /// <returns>A registration that removes the rule on disposal.</returns>
    public static IDisposable AddRule(
        this IValidationGroup group,
        Observable<ValidationResult> source
    ) => group.AddRule(source.Select(result => result.IsSuccess));

    /// <summary>
    /// Tracks a rule that passes when the predicate returns true for the latest value.
    /// </summary>
    /// <typeparam name="T">The type of value to validate.</typeparam>
    /// <param name="group">The group that includes the rule.</param>
    /// <param name="source">The stream of values to validate.</param>
    /// <param name="validator">The predicate that determines whether a value is valid.</param>
    /// <returns>A registration that removes the rule on disposal.</returns>
    public static IDisposable AddRule<T>(
        this IValidationGroup group,
        Observable<T> source,
        Func<T, bool> validator
    ) => group.AddRule(source.Select(validator));

    /// <summary>
    /// Tracks a rule using the validation result for the latest value.
    /// </summary>
    /// <typeparam name="T">The type of value to validate.</typeparam>
    /// <param name="group">The group that includes the rule.</param>
    /// <param name="source">The stream of values to validate.</param>
    /// <param name="validator">The function that produces a validation result for each value.</param>
    /// <returns>A registration that removes the rule on disposal.</returns>
    public static IDisposable AddRule<T>(
        this IValidationGroup group,
        Observable<T> source,
        Func<T, ValidationResult> validator
    ) => group.AddRule(source.Select(validator));

    #endregion

    #region ObserveValidity

    /// <summary>
    /// Reports validity from the property's current and future errors without running its validator.
    /// The stream completes with the property and ignores recoverable errors in its value stream.
    /// </summary>
    public static Observable<bool> ObserveValidity<T>(this BindableReactiveProperty<T> property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return ((INotifyDataErrorInfo)property)
            .ObserveValidity()
            .TakeUntil(property.IgnoreElements().IgnoreOnErrorResume());
    }

    /// <summary>
    /// Reports whether the object has no errors at subscription and on each error change.
    /// </summary>
    /// <remarks>
    /// The handler attaches before the initial notification so it observes synchronous
    /// corrections. Dispose the subscription to detach it. This overload also applies
    /// to an <see cref="IBindableReactiveProperty"/> reference and cannot observe completion.
    /// </remarks>
    public static Observable<bool> ObserveValidity(this INotifyDataErrorInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Observable.Create<bool>(observer =>
        {
            void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs args) =>
                observer.OnNext(!property.HasErrors);

            property.ErrorsChanged += OnErrorsChanged;
            try
            {
                observer.OnNext(!property.HasErrors);
            }
            catch
            {
                property.ErrorsChanged -= OnErrorsChanged;
                throw;
            }

            return Disposable.Create(() => property.ErrorsChanged -= OnErrorsChanged);
        });
    }

    #endregion
}
