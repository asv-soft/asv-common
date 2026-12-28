using R3;

namespace Asv.Modeling;

/// <summary>
/// Supplies an object and the signals that request a new check of its rules.
/// </summary>
/// <typeparam name="T">The type passed to each rule.</typeparam>
public interface IValidationSource<out T>
    where T : class
{
    /// <summary>
    /// Gets the object used both as the registration key and the input to the rules.
    /// A model implementing this interface directly can return itself.
    /// </summary>
    T Source { get; }

    /// <summary>
    /// Gets the stream of validation requests. Completion ends the registration.
    /// </summary>
    Observable<Unit> ValidationRequested { get; }
}
