namespace Asv.Modeling;

/// <summary>
/// Exposes a read-only identifier for an object.
/// </summary>
/// <typeparam name="TId">The identifier type.</typeparam>
public interface ISupportId<out TId>
{
    /// <summary>
    /// Gets the object identifier.
    /// </summary>
    TId Id { get; }
}
