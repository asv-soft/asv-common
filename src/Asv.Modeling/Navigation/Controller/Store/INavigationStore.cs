namespace Asv.Modeling;

/// <summary>
/// Persists and loads backward and forward navigation history stacks.
/// </summary>
public interface INavigationStore
{
    /// <summary>
    /// Loads persisted forward and backward navigation entries by invoking the supplied callbacks in push order.
    /// </summary>
    /// <param name="addForward">Callback invoked for each loaded forward history entry.</param>
    /// <param name="addBackward">Callback invoked for each loaded backward history entry.</param>
    void Load(Action<NavPath> addForward, Action<NavPath> addBackward);

    /// <summary>
    /// Saves the current forward and backward navigation history entries.
    /// </summary>
    /// <param name="forward">The forward stack entries ordered from oldest to newest.</param>
    /// <param name="backward">The backward stack entries ordered from oldest to newest.</param>
    void Save(IEnumerable<NavPath> forward, IEnumerable<NavPath> backward);
}
