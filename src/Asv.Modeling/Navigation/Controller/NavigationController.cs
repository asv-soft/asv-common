using Asv.Common;
using ObservableCollections;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Default implementation of <see cref="INavigationController{TBase}"/> that handles bubbled
/// <see cref="NavigateEvent{TBase}"/> requests and persists history through an <see cref="INavigationStore"/>.
/// </summary>
/// <typeparam name="TBase">The navigable and routed tree node type.</typeparam>
public class NavigationController<TBase> : AsyncDisposableOnce, INavigationController<TBase>
    where TBase : ISupportNavigation<TBase>, ISupportRoutedEvents<TBase>
{
    private readonly TBase _owner;
    private readonly INavigationStore _store;
    private readonly ReactiveProperty<TBase?> _selectedControl;
    private readonly ReactiveProperty<NavPath> _selectedPath;
    private readonly ObservableStack<NavPath> _backwardStack = new();
    private readonly ObservableStack<NavPath> _forwardStack = new();
    private readonly IDisposable _disposeIt;

    /// <summary>
    /// Initializes a new instance of the <see cref="NavigationController{TBase}"/> class,
    /// selecting <paramref name="owner"/> and loading saved stacks from <paramref name="store"/>.
    /// </summary>
    /// <param name="owner">The root node of the navigation tree.</param>
    /// <param name="store">The store used to load and persist navigation history stacks.</param>
    public NavigationController(TBase owner, INavigationStore store)
    {
        _owner = owner;
        _store = store;
        var dispose = Disposable.CreateBuilder();
        _selectedControl = new ReactiveProperty<TBase?>().AddTo(ref dispose);
        _selectedPath = new ReactiveProperty<NavPath>().AddTo(ref dispose);

        Backward = new ReactiveCommand((_, cancel) => BackwardAsync(cancel)).AddTo(ref dispose);
        Forward = new ReactiveCommand((_, cancel) => ForwardAsync(cancel)).AddTo(ref dispose);
        _backwardStack
            .ObserveCountChanged(true)
            .Subscribe(c => Backward.ChangeCanExecute(c != 0))
            .AddTo(ref dispose);
        _forwardStack
            .ObserveCountChanged(true)
            .Subscribe(c => Forward.ChangeCanExecute(c != 0))
            .AddTo(ref dispose);

        ForceSelect(_owner);

        store.Load(_forwardStack.Push, _backwardStack.Push);

        _owner.Events.Catch<NavigateEvent<TBase>>(OnNavigateEvent).AddTo(ref dispose);

        _disposeIt = dispose.Build();
    }

    private async ValueTask OnNavigateEvent(
        TBase owner,
        NavigateEvent<TBase> e,
        CancellationToken cancel
    )
    {
        var previousPath = _selectedPath.Value;
        if (previousPath == e.Path)
        {
            return;
        }

        await GoTo(e.Path, cancel).ConfigureAwait(false);
        if (!previousPath.IsEmpty)
        {
            _backwardStack.Push(previousPath);
        }

        _forwardStack.Clear();
    }

    /// <inheritdoc />
    public IObservableCollection<NavPath> BackwardStack => _backwardStack;

    /// <inheritdoc />
    public async ValueTask BackwardAsync(CancellationToken cancel = default)
    {
        if (_backwardStack.TryPop(out var path) == false)
        {
            return;
        }

        var previousPath = _selectedPath.Value;
        try
        {
            await GoTo(path, cancel).ConfigureAwait(false);
            if (!previousPath.IsEmpty)
            {
                _forwardStack.Push(previousPath);
            }
        }
        catch
        {
            _backwardStack.Push(path);
            throw;
        }
    }

    /// <inheritdoc />
    public ReactiveCommand Backward { get; }

    /// <inheritdoc />
    public IObservableCollection<NavPath> ForwardStack => _forwardStack;

    /// <inheritdoc />
    public async ValueTask ForwardAsync(CancellationToken cancel = default)
    {
        if (_forwardStack.TryPop(out var path) == false)
        {
            return;
        }

        var previousPath = _selectedPath.Value;
        try
        {
            await GoTo(path, cancel).ConfigureAwait(false);
            if (!previousPath.IsEmpty)
            {
                _backwardStack.Push(previousPath);
            }
        }
        catch
        {
            _forwardStack.Push(path);
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask<TBase> GoTo(NavPath navPath, CancellationToken cancel = default)
    {
        if (navPath.Count == 0)
        {
            throw new ArgumentException("Navigation path must not be empty.", nameof(navPath));
        }

        if (navPath[0] != _owner.Id)
        {
            throw new ArgumentException($"{nameof(navPath)} must start with root {_owner.Id}");
        }

        cancel.ThrowIfCancellationRequested();
        var next = _owner;
        for (var i = 1; i < navPath.Count; i++)
        {
            next = await next.Navigate(navPath[i], cancel).ConfigureAwait(false);
        }
        cancel.ThrowIfCancellationRequested();
        ForceSelect(next);
        if (next is ISupportFocus nextWithFocus)
        {
            nextWithFocus.Focus();
        }
        return next;
    }

    /// <inheritdoc />
    public ReactiveCommand Forward { get; }

    /// <inheritdoc />
    public void ForceSelect(TBase? viewModel)
    {
        if (viewModel == null)
        {
            return;
        }
        _selectedControl.Value = viewModel;
        _selectedPath.Value = new NavPath(viewModel.GetPathFromRoot<TBase, NavId>());
    }

    /// <inheritdoc />
    public ReadOnlyReactiveProperty<TBase?> SelectedControl => _selectedControl;

    /// <inheritdoc />
    public ReadOnlyReactiveProperty<NavPath> SelectedPath => _selectedPath;

    #region Dispose

    /// <summary>
    /// Disposes internal subscriptions and commands, saves navigation stacks to the store, and clears them.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> to release managed resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _disposeIt.Dispose();
            _store.Save(_forwardStack.Reverse(), _backwardStack.Reverse());
            _forwardStack.Clear();
            _backwardStack.Clear();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Asynchronously disposes internal subscriptions and commands, saves navigation stacks to the store, and clears them.
    /// </summary>
    protected override async ValueTask DisposeAsyncCore()
    {
        if (_disposeIt is IAsyncDisposable disposeItAsyncDisposable)
        {
            await disposeItAsyncDisposable.DisposeAsync();
        }
        else
        {
            _disposeIt.Dispose();
        }

        _store.Save(_forwardStack.Reverse(), _backwardStack.Reverse());
        _forwardStack.Clear();
        _backwardStack.Clear();
        await base.DisposeAsyncCore();
    }

    #endregion
}
