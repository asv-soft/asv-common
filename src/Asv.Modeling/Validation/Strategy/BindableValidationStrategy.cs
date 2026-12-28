using Asv.Common;
using R3;

namespace Asv.Modeling;

internal sealed class BindableValidationStrategy<T>(BindableReactiveProperty<T> property)
    : IValidationStrategy<T>
{
    public Observable<bool> Observe(Func<T, ValidationResult> validate)
    {
        property.EnableValidation(value =>
        {
            var result = validate(value);
            return result.IsSuccess
                ? null
                : result.ValidationException?.GetExceptionWithLocalizationOrSelf()
                    ?? new UnknownValidationException();
        });

        return property.ObserveValidity();
    }

    public void ForceValidate() => property.ForceValidate();
}
