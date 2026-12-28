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

        // A native validator can outlive the registration. Capture only its rules.
        var rules = _rules;
        Validity = strategy.Observe(value => Validate(rules, value));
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

            if (result.IsFailed)
            {
                return result;
            }
        }

        return ValidationResult.Success;
    }
}
