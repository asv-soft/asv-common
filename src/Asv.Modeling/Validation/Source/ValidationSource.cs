using System.ComponentModel;
using System.Runtime.CompilerServices;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Creates validation sources for existing objects.
/// </summary>
public static class ValidationSource
{
    /// <summary>
    /// Creates a source for manual validation. Use <see cref="ValidationSource{T}.WhenChanged{TValue}"/>
    /// to request validation on subsequent changes.
    /// </summary>
    public static ValidationSource<T> CreateFor<T>(T source)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ValidationSource<T>(source);
    }

    /// <summary>
    /// Requests validation on every property change notification from the model.
    /// </summary>
    public static ValidationSource<T> WhenAnyPropertyChanged<T>(this ValidationSource<T> source)
        where T : class, INotifyPropertyChanged
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.AddProperty(null);
    }

    /// <summary>
    /// Requests validation when the selected property changes. Chain calls for multiple properties.
    /// A global change notification triggers one check for the entire selection.
    /// </summary>
    /// <param name="source">The validation source to configure.</param>
    /// <param name="selector">An inline property selector such as <c>x => x.Port</c>.</param>
    /// <param name="expression">The selector text supplied by the compiler.</param>
    public static ValidationSource<T> WhenPropertyChanged<T, TProperty>(
        this ValidationSource<T> source,
        Func<T, TProperty> selector,
        [CallerArgumentExpression(nameof(selector))] string? expression = null
    )
        where T : class, INotifyPropertyChanged
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selector);
        return source.AddProperty(PropertyName(expression));
    }

    /// <summary>
    /// Observes a child property using two inline selectors, such as
    /// <c>x => x.Connection, c => c.Port</c>. Replacing or clearing the child requests a check.
    /// </summary>
    public static ValidationSource<T> WhenPropertyChanged<T, TChild, TProperty>(
        this ValidationSource<T> source,
        Func<T, TChild?> childSelector,
        Func<TChild, TProperty> propertySelector,
        [CallerArgumentExpression(nameof(childSelector))] string? childExpression = null,
        [CallerArgumentExpression(nameof(propertySelector))] string? propertyExpression = null
    )
        where T : class, INotifyPropertyChanged
        where TChild : class, INotifyPropertyChanged
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(childSelector);
        ArgumentNullException.ThrowIfNull(propertySelector);
        return source.AddChildProperty(
            PropertyName(childExpression),
            childSelector,
            PropertyName(propertyExpression)
        );
    }

    private static string PropertyName(string? expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return expression[(expression.LastIndexOf('.') + 1)..];
    }
}

/// <summary>
/// Configures the signals that trigger validation of an existing object.
/// Each registration subscribes to the streams configured at registration time.
/// </summary>
public sealed class ValidationSource<T> : IValidationSource<T>
    where T : class
{
    private readonly List<Observable<Unit>> _changes = [];

    /// <summary>
    /// A <see langword="null"/> entry selects all properties regardless of other selectors.
    /// </summary>
    private HashSet<string?>? _propertyNames;
    private List<(
        string Parent,
        Func<T, INotifyPropertyChanged?> Select,
        string Property
    )>? _childProperties;

    internal ValidationSource(T source) => Source = source;

    /// <inheritdoc />
    public T Source { get; }

    /// <inheritdoc />
    public Observable<Unit> ValidationRequested
    {
        get
        {
            if (_propertyNames != null && Source is INotifyPropertyChanged model)
            {
                var properties = ObserveProperties(model, _propertyNames.ToHashSet());
                return _changes.Count == 0 ? properties : MergeRequests([.. _changes, properties]);
            }

            return _changes.Count switch
            {
                0 => Observable.Never<Unit>(),
                1 => _changes[0],
                _ => MergeRequests(_changes.ToArray()),
            };
        }
    }

    /// <summary>
    /// Adds a stream of change notifications for future registrations.
    /// The registration ends when all configured streams complete successfully or one fails.
    /// </summary>
    /// <remarks>
    /// Stream subscriptions must dispose without throwing. Otherwise, other subscriptions
    /// in the same registration may remain attached.
    /// </remarks>
    public ValidationSource<T> WhenChanged<TValue>(Observable<TValue> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _changes.Add(changes.AsUnitObservable());
        return this;
    }

    internal ValidationSource<T> AddProperty(string? name)
    {
        (_propertyNames ??= []).Add(name);
        return this;
    }

    internal ValidationSource<T> AddChildProperty(
        string parent,
        Func<T, INotifyPropertyChanged?> select,
        string property
    )
    {
        (_childProperties ??= []).Add((parent, select, property));
        return AddProperty(parent);
    }

    /// <summary>
    /// Shares one handler for the selected root properties. Child subscriptions switch before
    /// the parent notification reaches validation so they can observe synchronous corrections.
    /// </summary>
    private Observable<Unit> ObserveProperties(INotifyPropertyChanged model, HashSet<string?> names)
    {
        var changes = PropertyChanges(model);
        if (_childProperties == null)
        {
            return Filter(changes, names);
        }

        var shared = changes.Share();
        var root = Source;
        var streams = new List<Observable<Unit>>();
        foreach (var group in _childProperties.GroupBy(x => x.Parent))
        {
            var parent = group.Key;
            var select = group.First().Select;
            var properties = group.Select(x => (string?)x.Property).ToHashSet();
            streams.Add(
                shared
                    .Where(name => string.IsNullOrEmpty(name) || name == parent)
                    .Prepend(parent)
                    .Select(_ =>
                        select(root) is { } child
                            ? Filter(PropertyChanges(child), properties)
                            : Observable.Never<Unit>()
                    )
                    .Switch()
            );
        }

        streams.Add(Filter(shared, names));
        return MergeRequests(streams.ToArray());
    }

    /// <summary>
    /// Uses <c>FromEvent</c> because <c>ObservePropertyChanged</c> in R3 1.3.1 leaves the
    /// handler attached on disposal. See <see href="https://github.com/Cysharp/R3/pull/381">R3 PR #381</see>.
    /// </summary>
    private static Observable<string?> PropertyChanges(INotifyPropertyChanged model) =>
        Observable.FromEvent<PropertyChangedEventHandler, string?>(
            static emit => (_, args) => emit(args.PropertyName),
            handler => model.PropertyChanged += handler,
            handler => model.PropertyChanged -= handler
        );

    private static Observable<Unit> Filter(Observable<string?> changes, HashSet<string?> names) =>
        names.Contains(null)
            ? changes.AsUnitObservable()
            : changes
                .Where(name => string.IsNullOrEmpty(name) || names.Contains(name))
                .AsUnitObservable();

    /// <summary>
    /// Rolls back earlier subscriptions if a later <c>Subscribe</c> throws.
    /// In R3 1.3.1, <c>Merge</c> leaves those subscriptions attached.
    /// </summary>
    private static Observable<Unit> MergeRequests(Observable<Unit>[] streams) =>
        Observable.Create<Unit>(observer =>
        {
            var remaining = streams.Length;
            void Complete(Result result)
            {
                if (result.IsFailure || --remaining == 0)
                {
                    observer.OnCompleted(result);
                }
            }

            var subscriptions = new CompositeDisposable();
            try
            {
                foreach (var stream in streams)
                {
                    if (observer.IsDisposed)
                    {
                        break;
                    }

                    subscriptions.Add(
                        stream.Subscribe(observer.OnNext, observer.OnErrorResume, Complete)
                    );
                }

                return subscriptions;
            }
            catch
            {
                subscriptions.Dispose();
                throw;
            }
        });
}
