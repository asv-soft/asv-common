using Asv.Common;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Default implementation of <see cref="IUndoController"/> for a routed event owner.
/// </summary>
/// <typeparam name="TBase">The routed event node type.</typeparam>
public sealed class UndoController<TBase> : AsyncDisposableOnce, IUndoController
    where TBase : ISupportRoutedEvents<TBase>
{
    private readonly Subject<(string, IUndoChange)> _changes = new();
    private readonly Dictionary<string, UndoChangeHandlerRegistration> _registration = new(4);
    private readonly IDisposable _subscription;
    private int _suppressChangePublicationCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="UndoController{TBase}"/> class.
    /// </summary>
    /// <param name="owner">The node that publishes undo events.</param>
    public UndoController(TBase owner)
    {
        _subscription = _changes
            .Where(_ => !IsChangePublicationSuppressed)
            .SubscribeAwait(
                owner,
                (change, sender, cancel) =>
                    sender.Rise(new UndoEvent<TBase>(sender, change.Item2, change.Item1), cancel)
            );
    }

    private bool IsChangePublicationSuppressed =>
        Volatile.Read(ref _suppressChangePublicationCount) > 0;

    /// <inheritdoc />
    public IUndoChangeSink<TChange> Register<TChange>(
        string registrationId,
        AsyncUndoCallback<TChange> undo,
        AsyncUndoCallback<TChange> redo,
        Func<TChange> factory
    )
        where TChange : IUndoChange
    {
        if (_registration.ContainsKey(registrationId))
        {
            throw new UndoException(
                $"Change handler with id '{registrationId}' already registered"
            );
        }

        var changes = new UndoChangeHandlerRegistration<TChange>(
            registrationId,
            undo,
            redo,
            factory,
            _changes,
            RemoveRegistration
        );
        _registration.Add(registrationId, changes);
        return changes;
    }

    private void RemoveRegistration(string registrationId)
    {
        if (_registration.Remove(registrationId, out var registration))
        {
            registration.Dispose();
        }
    }

    /// <inheritdoc />
    public IUndoChangeHandler this[string registrationId] => _registration[registrationId];

    /// <inheritdoc />
    public IDisposable SuppressChangePublication()
    {
        Interlocked.Increment(ref _suppressChangePublicationCount);
        return Disposable.Create(
            this,
            static controller =>
                Interlocked.Decrement(ref controller._suppressChangePublicationCount)
        );
    }

    /// <summary>
    /// Disposes the event subscription, active registrations, and internal change stream.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> to release managed resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _subscription.Dispose();
            foreach (var registration in _registration.Values.ToArray())
            {
                registration.Dispose();
            }
            _registration.Clear();
            _changes.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Asynchronously disposes the event subscription, active registrations, and internal change stream.
    /// </summary>
    protected override async ValueTask DisposeAsyncCore()
    {
        _subscription.Dispose();
        foreach (var registration in _registration.Values.ToArray())
        {
            await registration.DisposeAsync();
        }
        _registration.Clear();
        _changes.Dispose();
        await base.DisposeAsyncCore();
    }
}
