using R3;

namespace Asv.Modeling;

/// <summary>
/// Exposes change-tracking state for an object.
/// </summary>
public interface ISupportChangeTracking
{
    /// <summary>
    /// Gets a reactive property indicating whether the object currently has unsaved changes.
    /// </summary>
    ReadOnlyReactiveProperty<bool> HasChanges { get; }
}
