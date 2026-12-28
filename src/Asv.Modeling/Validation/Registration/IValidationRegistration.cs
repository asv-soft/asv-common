using Asv.Common;

namespace Asv.Modeling;

/// <summary>
/// Configures validation rules for a single source.
/// </summary>
/// <remarks>
/// Calling <see cref="IDisposable.Dispose"/> stops tracking and releases the registration's
/// rules without disposing the source or clearing existing property errors.
/// </remarks>
/// <typeparam name="T">The value checked by the rules.</typeparam>
public interface IValidationRegistration<T> : IDisposable
{
    /// <summary>
    /// Appends a rule without validating the current value. Validation stops at the first failure.
    /// </summary>
    /// <remarks>
    /// If a rule throws, the result contains an <see cref="UnknownValidationException"/>
    /// with the original exception as its inner exception.
    /// Rules must not mutate the model or trigger another validation.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="rule"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The registration has been disposed.
    /// </exception>
    IValidationRegistration<T> AddRule(Func<T, ValidationResult> rule);

    /// <summary>
    /// Checks the current value immediately. An empty set of rules passes.
    /// </summary>
    IValidationRegistration<T> ForceValidate();
}
