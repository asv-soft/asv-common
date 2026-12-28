using Asv.Common;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Connects one validation source to the rules of a registration.
/// </summary>
/// <typeparam name="T">The value checked by the rules.</typeparam>
public interface IValidationStrategy<T>
{
    /// <summary>
    /// Reports validity changes and completes when the source stops tracking.
    /// The group subscribes once and owns the subscription.
    /// </summary>
    Observable<bool> Observe(Func<T, ValidationResult> validate);

    /// <summary>
    /// Checks the source's current value and reports the result through the same subscription.
    /// </summary>
    void ForceValidate();
}
