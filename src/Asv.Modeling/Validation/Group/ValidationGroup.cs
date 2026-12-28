using Asv.Common;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Combines validation rules into a single validity state. Use a standalone group
/// for independent rules or <see cref="ValidationController{TBase}"/> for a tree node.
/// </summary>
/// <inheritdoc cref="IValidationGroup" path="/remarks"/>
public class ValidationGroup : AsyncDisposableOnceBag, IValidationGroup
{
    private readonly ReactiveProperty<bool> _isValid = new(true);
    private readonly Dictionary<object, ValidationObserver> _registrations = new(
        ReferenceEqualityComparer.Instance
    );
    private int _invalidCount;
    private int _subscriptionDepth;
    private bool _isPublishing;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationGroup"/> class.
    /// An empty group is valid.
    /// </summary>
    public ValidationGroup()
    {
        _isValid.AddTo(ref DisposableBag);
    }

    /// <inheritdoc />
    public ReadOnlyReactiveProperty<bool> IsValid => _isValid;

    /// <inheritdoc />
    public IValidationRegistration<T> RegisterFor<T>(object key, IValidationStrategy<T> strategy)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(strategy);
        ThrowIfDisposed();
        var observer = new ValidationObserver(this, key);
        var registration = new ValidationRegistration<T>(strategy, observer);
        Subscribe(registration.Validity, observer);
        return registration;
    }

    /// <inheritdoc />
    public IDisposable AddRule(Observable<bool> isValid)
    {
        ArgumentNullException.ThrowIfNull(isValid);
        var observer = new ValidationObserver(this);
        Subscribe(isValid, observer);
        return observer;
    }

    private void Subscribe(Observable<bool> isValid, ValidationObserver observer)
    {
        ThrowIfDisposed();
        // R3 properties emit their current value before attaching the observer.
        // Defer callbacks that could correct the source until it can report that change.
        _subscriptionDepth++;
        try
        {
            observer.Attach();
            if (!observer.IsDisposed)
            {
                observer.Subscribe(isValid);
            }
        }
        catch
        {
            observer.Dispose();
            throw;
        }
        finally
        {
            _subscriptionDepth--;
            PublishValidity();
        }
    }

    /// <summary>
    /// Disposes all registrations before releasing the group's remaining resources.
    /// </summary>
    /// <exception cref="AggregateException">One or more registrations failed to dispose.</exception>
    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing)
            {
                DisposeRegistrations();
            }
        }
        finally
        {
            base.Dispose(disposing);
        }
    }

    /// <inheritdoc cref="Dispose(bool)"/>
    protected override async ValueTask DisposeAsyncCore()
    {
        try
        {
            DisposeRegistrations();
        }
        finally
        {
            await base.DisposeAsyncCore().ConfigureAwait(false);
        }
    }

    private void DisposeRegistrations()
    {
        List<Exception>? errors = null;
        foreach (var observer in _registrations.Values)
        {
            try
            {
                observer.Dispose();
            }
            catch (Exception error)
            {
                (errors ??= []).Add(error);
            }
        }

        _registrations.Clear();
        if (errors != null)
        {
            throw new AggregateException(errors);
        }
    }

    private void PublishValidity()
    {
        if (_isPublishing || _subscriptionDepth != 0)
        {
            return;
        }

        _isPublishing = true;
        try
        {
            while (!IsDisposed && _isValid.Value != (_invalidCount == 0))
            {
                _isValid.Value = _invalidCount == 0;
            }
        }
        finally
        {
            _isPublishing = false;
        }
    }

    private sealed class ValidationObserver(ValidationGroup group, object? source = null)
        : Observer<bool>
    {
        private readonly object _key = source ?? new object();
        private bool _isValid = source != null;
        private Observer<bool>? _upstream;

        public void Attach()
        {
            // Transfer the previous result before disposal can reenter registration.
            var previous = group._registrations.GetValueOrDefault(_key);
            group._registrations[_key] = this;
            if (previous != null)
            {
                _isValid = previous._isValid;
                previous.Dispose();
                group.ThrowIfDisposed();
            }
            else if (!_isValid)
            {
                group._invalidCount++;
            }
        }

        public void Subscribe(Observable<bool> sourceValidity)
        {
            // R3 calls DisposeCore before detaching upstream. Own the subscription separately
            // so an IsValid subscriber cannot trigger this rule during removal.
            _upstream = this.Wrap();
            sourceValidity.Subscribe(_upstream);
        }

        protected override void OnNextCore(bool value) => Update(value);

        protected override void OnErrorResumeCore(Exception error) => Update(false);

        protected override void OnCompletedCore(Result result) { }

        protected override void DisposeCore()
        {
            var removed =
                !group.IsDisposed
                && group._registrations.GetValueOrDefault(_key) == this
                && group._registrations.Remove(_key);
            try
            {
                _upstream?.Dispose();
            }
            finally
            {
                if (removed)
                {
                    Update(true);
                }
            }
        }

        private void Update(bool current)
        {
            if (_isValid == current || group.IsDisposed)
            {
                return;
            }

            _isValid = current;
            group._invalidCount += current ? -1 : 1;
            group.PublishValidity();
        }
    }
}
