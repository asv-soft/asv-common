using Asv.Common;
using R3;

namespace Asv.Modeling;

internal sealed class ValidationStrategy<T>(Func<T> getValue, Observable<Unit> changes)
    : IValidationStrategy<T>
{
    private Action? _check;

    public Observable<bool> Observe(Func<T, ValidationResult> validate) =>
        Observable.Create<bool>(observer =>
        {
            // Ignore synchronous replay while the caller is still setting up the rules.
            var subscription = changes.Subscribe(
                _ => _check?.Invoke(),
                observer.OnErrorResume,
                observer.OnCompleted
            );
            _check = Check;
            return subscription;

            void Check()
            {
                ValidationResult result;
                try
                {
                    result = validate(getValue());
                }
                catch (Exception error)
                {
                    observer.OnErrorResume(error);
                    return;
                }

                observer.OnNext(result.IsSuccess);
            }
        });

    public void ForceValidate() => _check?.Invoke();
}
