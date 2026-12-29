namespace Asv.Modeling;

/// <summary>
/// Marks an object as capable of receiving focus.
/// </summary>
public interface ISupportFocus
{
    /// <summary>
    /// Requests focus for this object.
    /// </summary>
    void Focus();
}
