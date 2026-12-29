using Asv.Common;

namespace Asv.Modeling;

/// <summary>
/// Default implementation of <see cref="IRoutedEventController{TBase}"/> for a tree node.
/// </summary>
/// <typeparam name="T">The tree node type.</typeparam>
/// <param name="owner">The node that owns this controller.</param>
public class RoutedEventController<T>(T owner) : AsyncDisposableOnceBag, IRoutedEventController<T>
    where T : ISupportRoutedEvents<T>
{
    private RoutedEventHandler<T>? _routedEventHandler;

    /// <inheritdoc />
    public T Owner => owner;

    /// <inheritdoc />
    public async ValueTask Rise(AsyncRoutedEvent<T> routedEvent, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(routedEvent);
        cancel.ThrowIfCancellationRequested();

        if (IsDisposed)
        {
            return;
        }
        var handlers = _routedEventHandler;
        if (handlers != null)
        {
            foreach (var handler in handlers.GetInvocationList())
            {
                cancel.ThrowIfCancellationRequested();
                await ((RoutedEventHandler<T>)handler)(Owner, routedEvent, cancel);

                if (routedEvent.IsHandled)
                {
                    return;
                }
            }
        }

        switch (routedEvent.Strategy)
        {
            case RoutingStrategy.Bubble:
                if (Owner.Parent is not null)
                {
                    cancel.ThrowIfCancellationRequested();
                    await Owner.Parent.Events.Rise(routedEvent, cancel);
                }
                break;
            case RoutingStrategy.Tunnel:
                foreach (var child in Owner.GetChildren())
                {
                    cancel.ThrowIfCancellationRequested();
                    await child.Events.Rise(routedEvent, cancel);
                    if (routedEvent.IsHandled)
                    {
                        return;
                    }
                }
                break;
            case RoutingStrategy.Direct:
                // do nothing
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    /// <inheritdoc />
    public IDisposable Catch<TEvent>(RoutedEventHandler<T, TEvent> handler)
        where TEvent : AsyncRoutedEvent<T>
    {
        ArgumentNullException.ThrowIfNull(handler);

        return Catch(Wrapper);

        async ValueTask Wrapper(T sender, AsyncRoutedEvent<T> e, CancellationToken cancel)
        {
            if (e is TEvent eve)
            {
                await handler(sender, eve, cancel);
            }
        }
    }

    /// <inheritdoc />
    public IDisposable Catch<TEvent>(Action<TEvent> handler)
        where TEvent : AsyncRoutedEvent<T>
    {
        ArgumentNullException.ThrowIfNull(handler);

        return Catch(Wrapper);

        ValueTask Wrapper(T sender, AsyncRoutedEvent<T> e, CancellationToken cancel)
        {
            if (e is TEvent ev)
            {
                handler(ev);
            }
            return ValueTask.CompletedTask;
        }
    }

    /// <inheritdoc />
    public IDisposable Catch(RoutedEventHandler<T> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        _routedEventHandler += handler;
        return R3.Disposable.Create(handler, RemoveHandler);
    }

    private void RemoveHandler(RoutedEventHandler<T> handler)
    {
        if (_routedEventHandler == null)
        {
            return;
        }
        _routedEventHandler -= handler;
    }

    /// <summary>
    /// Clears registered routed event handlers and releases managed resources.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> to release managed resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _routedEventHandler = null;
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Asynchronously clears registered routed event handlers and releases managed resources.
    /// </summary>
    protected override async ValueTask DisposeAsyncCore()
    {
        _routedEventHandler = null;
        await base.DisposeAsyncCore();
    }
}
