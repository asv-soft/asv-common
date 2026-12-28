namespace Asv.Modeling;

/// <summary>
/// Exposes the validation state of a node and its descendants.
/// </summary>
public interface ISupportValidation
{
    /// <summary>
    /// Gets the validation controller owned by this node.
    /// </summary>
    IValidationController Validation { get; }
}
