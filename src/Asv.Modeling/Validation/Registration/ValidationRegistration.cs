using Asv.Common;
using R3;

namespace Asv.Modeling;

internal sealed class ValidationRegistration<T> : IValidationRegistration<T>
{
    private readonly Observer<bool> _observer;
    private readonly IValidationStrategy<T> _strategy;
    private readonly List<Func<T, ValidationResult>> _rules = [];

    public ValidationRegistration(IValidationStrategy<T> strategy, Observer<bool> observer)
    {
        _observer = observer;
        _strategy = strategy;

        var rules = _rules;
        Validity = strategy.Observe(value => Validate(rules, value)).Do(onDispose: rules.Clear);
    }

    public Observable<bool> Validity { get; }

    public IValidationRegistration<T> AddRule(Func<T, ValidationResult> rule)
    {
        ObjectDisposedException.ThrowIf(_observer.IsDisposed, this);
        ArgumentNullException.ThrowIfNull(rule);
        _rules.Add(rule);
        return this;
    }

    public IValidationRegistration<T> ForceValidate()
    {
        ObjectDisposedException.ThrowIf(_observer.IsDisposed, this);
        _strategy.ForceValidate();
        return this;
    }

    public void Dispose() => _observer.Dispose();

    /// <summary>
    /// Stops at the first failure or when a rule disposes the registration and clears the list.
    /// </summary>
    private static ValidationResult Validate(List<Func<T, ValidationResult>> rules, T value)
    {
        foreach (var rule in rules)
        {
            ValidationResult result;
            try
            {
                result = rule(value);
            }
            catch (Exception error)
            {
                var unknown = ValidationResult.FailAsUnknown.ValidationException;
                return new UnknownValidationException(
                    unknown?.Message,
                    error,
                    unknown?.LocalizedMessage
                );
            }

            if (result.IsFailed || rules.Count == 0)
            {
                return result;
            }
        }

        return ValidationResult.Success;
    }
}
