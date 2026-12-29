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

    /// <summary>
    /// Subscribes to a rule and defers validity notifications until all nested subscriptions finish.
    /// </summary>
    /// <remarks>
    /// R3 properties replay their current value before attaching the observer. Publishing
    /// during that replay could cause the observer to miss a synchronous correction.
    /// </remarks>
    private void Subscribe(Observable<bool> isValid, ValidationObserver observer)
    {
        ThrowIfDisposed();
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

        /// <summary>
        /// Takes over the previous result before disposal can trigger another registration.
        /// </summary>
        public void Attach()
        {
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

        /// <summary>
        /// Tracks the rule through a separately owned subscription.
        /// </summary>
        /// <remarks>
        /// R3 calls <c>DisposeCore</c> before detaching upstream. The separate subscription
        /// lets the group detach the rule before notifying <see cref="ValidationGroup.IsValid"/> subscribers.
        /// </remarks>
        public void Subscribe(Observable<bool> sourceValidity)
        {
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
