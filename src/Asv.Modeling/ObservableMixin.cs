using Asv.Common;
using ObservableCollections;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Provides synchronization, disposal, and bulk-removal extension methods for observable collections and synchronized views.
/// </summary>
public static class ObservableMixin
{
    /// <summary>
    /// Populates <paramref name="dest"/> from <paramref name="src"/>, reacts to add/remove notifications,
    /// and on disposal removes destination items matching <paramref name="filterToRemove"/> for current items in <paramref name="src"/>.
    /// </summary>
    /// <typeparam name="TOrigin">The source item type.</typeparam>
    /// <typeparam name="TColl">The destination collection element type.</typeparam>
    /// <typeparam name="TDest">The created destination item type.</typeparam>
    /// <param name="src">The source observable collection.</param>
    /// <param name="dest">The destination collection to populate.</param>
    /// <param name="addAction">Factory that creates a destination item for a source item, or returns <see langword="null"/> to skip adding it.</param>
    /// <param name="filterToRemove">Predicate matching a source item to the corresponding destination item(s) to remove.</param>
    /// <param name="disposeDestRemoved">Whether to dispose removed destination items that implement <see cref="IDisposable"/>.</param>
    /// <param name="synchronizationContext">Optional synchronization context on which add/remove callbacks are observed.</param>
    /// <returns>
    /// A disposable subscription that unsubscribes from <paramref name="src"/> and removes items from <paramref name="dest"/>
    /// matching <paramref name="filterToRemove"/> for the items currently present in <paramref name="src"/>.
    /// </returns>
    public static IDisposable PopulateTo<TOrigin, TColl, TDest>(
        this IObservableCollection<TOrigin> src,
        ICollection<TColl> dest,
        Func<TOrigin, TDest?> addAction,
        Func<TOrigin, TDest, bool> filterToRemove,
        bool disposeDestRemoved = true,
        SynchronizationContext? synchronizationContext = null
    )
        where TDest : TColl
    {
        var sub1 = src.ObserveAdd()
            .Select(x => x.Value)
            .ObserveOn(synchronizationContext)
            .Subscribe(addAction, OnItemAdd);

        var sub2 = src.ObserveRemove()
            .ObserveOn(synchronizationContext)
            .Subscribe(dest, OnItemRemove);

        foreach (var item in src)
        {
            OnItemAdd(item, addAction);
        }

        return Disposable.Combine(sub1, sub2, Disposable.Create(OnDisposed));

        // Local function to remove all populated items from dest
        void OnDisposed()
        {
            var itemsToDelete = new List<TDest>(src.Count);
            foreach (var origin in src)
            {
                foreach (var item in dest)
                {
                    if (item is TDest destItem && filterToRemove(origin, destItem))
                    {
                        itemsToDelete.Add(destItem);
                    }
                }
            }

            foreach (var dest1 in itemsToDelete)
            {
                dest.Remove(dest1);
                if (disposeDestRemoved)
                {
                    (dest1 as IDisposable)?.Dispose();
                }
            }
        }

        // Local function to remove populated item, when it was removed from src
        void OnItemRemove(CollectionRemoveEvent<TOrigin> x, ICollection<TColl> d)
        {
            var itemsToDelete = new List<TDest>(1);
            foreach (var item in d)
            {
                if (item is TDest destItem && filterToRemove(x.Value, destItem))
                {
                    itemsToDelete.Add(destItem);
                }
            }

            foreach (var dest1 in itemsToDelete)
            {
                d.Remove(dest1);
                if (disposeDestRemoved)
                {
                    (dest1 as IDisposable)?.Dispose();
                }
            }
        }

        // Local function to add populated item, when it was added to src
        void OnItemAdd(TOrigin x, Func<TOrigin, TDest?> cb)
        {
            var item = cb(x);
            if (item != null)
            {
                dest.Add(item);
            }
        }
    }

    /// <summary>
    /// Subscribes to additions and removals in <paramref name="src"/> filtered to items of type <typeparamref name="TFilter"/>.
    /// </summary>
    /// <typeparam name="TOrigin">The source collection item type.</typeparam>
    /// <typeparam name="TFilter">The derived item type to observe.</typeparam>
    /// <param name="src">The source observable collection.</param>
    /// <param name="addAction">Callback invoked when a matching item is added.</param>
    /// <param name="removeAction">Callback invoked when a matching item is removed.</param>
    /// <param name="synchronizationContext">Optional synchronization context on which callbacks are observed.</param>
    /// <returns>A disposable subscription that unsubscribes both handlers.</returns>
    public static IDisposable OnAddOrRemove<TOrigin, TFilter>(
        this IObservableCollection<TOrigin> src,
        Action<TFilter> addAction,
        Action<TFilter> removeAction,
        SynchronizationContext? synchronizationContext = null
    )
        where TFilter : TOrigin
    {
        var sub1 = src.ObserveAdd()
            .Select(x => x.Value)
            .Where(x => x is TFilter)
            .Cast<TOrigin, TFilter>()
            .ObserveOn(synchronizationContext)
            .Subscribe(addAction);
        var sub2 = src.ObserveRemove()
            .Select(x => x.Value)
            .Where(x => x is TFilter)
            .Cast<TOrigin, TFilter>()
            .ObserveOn(synchronizationContext)
            .Subscribe(removeAction);
        return Disposable.Combine(sub1, sub2);
    }

    /// <summary>
    /// Disposes each view reported by remove notifications from <paramref name="src"/>
    /// (reset/clear and replace actions are not observed).
    /// </summary>
    /// <typeparam name="TModel">The source model type.</typeparam>
    /// <typeparam name="TView">The disposable view type.</typeparam>
    /// <param name="src">The synchronized view to observe.</param>
    /// <param name="synchronizationContext">Optional synchronization context on which disposal runs.</param>
    /// <returns>A disposable subscription that stops disposing removed views.</returns>
    public static IDisposable DisposeMany<TModel, TView>(
        this ISynchronizedView<TModel, TView> src,
        SynchronizationContext? synchronizationContext = null
    )
        where TView : IDisposable
    {
        return src.ObserveRemove()
            .ObserveOn(synchronizationContext)
            .Subscribe(x => x.Value.View.Dispose());
    }

    /// <summary>
    /// Disposes each view reported by remove notifications from <paramref name="src"/>
    /// (reset/clear and replace actions are not observed) and registers the subscription with <paramref name="subscriptionDispose"/>.
    /// </summary>
    /// <typeparam name="TModel">The source model type.</typeparam>
    /// <typeparam name="TView">The disposable view type.</typeparam>
    /// <param name="src">The synchronized view to observe.</param>
    /// <param name="subscriptionDispose">The composite disposable that owns the subscription.</param>
    /// <param name="synchronizationContext">Optional synchronization context on which disposal runs.</param>
    /// <returns>The original <paramref name="src"/> view for fluent chaining.</returns>
    public static ISynchronizedView<TModel, TView> DisposeMany<TModel, TView>(
        this ISynchronizedView<TModel, TView> src,
        CompositeDisposable subscriptionDispose,
        SynchronizationContext? synchronizationContext = null
    )
        where TView : IDisposable
    {
        src.ObserveRemove()
            .ObserveOn(synchronizationContext)
            .Subscribe(x => x.Value.View.Dispose())
            .DisposeItWith(subscriptionDispose);
        return src;
    }

    /// <summary>
    /// Disposes each item reported by remove notifications from <paramref name="src"/>
    /// (reset/clear and replace actions are not observed).
    /// </summary>
    /// <typeparam name="T">The disposable item type.</typeparam>
    /// <param name="src">The observable collection to observe.</param>
    /// <param name="synchronizationContext">Optional synchronization context on which disposal runs.</param>
    /// <returns>A disposable subscription that stops disposing removed items.</returns>
    public static IDisposable DisposeRemovedItems<T>(
        this IObservableCollection<T> src,
        SynchronizationContext? synchronizationContext = null
    )
        where T : IDisposable
    {
        return src.ObserveRemove()
            .ObserveOn(synchronizationContext)
            .Subscribe(x => x.Value.Dispose());
    }

    #region ClearWithItemsDispose

    /// <summary>
    /// Disposes all items in <paramref name="src"/> and then clears the list.
    /// </summary>
    /// <typeparam name="T">The disposable item type.</typeparam>
    /// <param name="src">The observable list to clear.</param>
    public static void ClearWithItemsDispose<T>(this ObservableList<T> src)
        where T : IDisposable
    {
        src.CollectionItemsDispose();
        src.Clear();
    }

    /// <summary>
    /// Disposes all values in <paramref name="src"/> and then clears the dictionary.
    /// </summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <typeparam name="TValue">The disposable dictionary value type.</typeparam>
    /// <param name="src">The observable dictionary to clear.</param>
    public static void ClearWithItemsDispose<TKey, TValue>(
        this ObservableDictionary<TKey, TValue> src
    )
        where TKey : notnull
        where TValue : IDisposable
    {
        src.CollectionItemsDispose();
        src.Clear();
    }

    /// <summary>
    /// Disposes all items in <paramref name="src"/> and then clears the queue.
    /// </summary>
    /// <typeparam name="T">The disposable item type.</typeparam>
    /// <param name="src">The observable queue to clear.</param>
    public static void ClearWithItemsDispose<T>(this ObservableQueue<T> src)
        where T : IDisposable
    {
        src.CollectionItemsDispose();
        src.Clear();
    }

    /// <summary>
    /// Disposes all items in <paramref name="src"/> and then clears the hash set.
    /// </summary>
    /// <typeparam name="T">The disposable item type.</typeparam>
    /// <param name="src">The observable hash set to clear.</param>
    public static void ClearWithItemsDispose<T>(this ObservableHashSet<T> src)
        where T : IDisposable
    {
        src.CollectionItemsDispose();
        src.Clear();
    }

    /// <summary>
    /// Disposes all items in <paramref name="src"/> and then clears the stack.
    /// </summary>
    /// <typeparam name="T">The disposable item type.</typeparam>
    /// <param name="src">The observable stack to clear.</param>
    public static void ClearWithItemsDispose<T>(this ObservableStack<T> src)
        where T : IDisposable
    {
        src.CollectionItemsDispose();
        src.Clear();
    }

    private static void CollectionItemsDispose<T>(this IObservableCollection<T> src)
        where T : IDisposable
    {
        foreach (var item in src)
        {
            item.Dispose();
        }
    }

    private static void CollectionItemsDispose<TKey, TValue>(
        this IObservableCollection<KeyValuePair<TKey, TValue>> src
    )
        where TKey : notnull
        where TValue : IDisposable
    {
        foreach (var item in src)
        {
            item.Value.Dispose();
        }
    }

    #endregion

    #region RemoveAll

    /// <summary>
    /// Removes all items from <paramref name="src"/> using <c>RemoveRange</c>, raising a remove notification rather than a reset.
    /// </summary>
    /// <typeparam name="T">The list item type.</typeparam>
    /// <param name="src">The observable list to empty.</param>
    public static void RemoveAll<T>(this ObservableList<T> src)
    {
        src.RemoveRange(0, src.Count);
    }

    /// <summary>
    /// Removes all key-value pairs from <paramref name="src"/> using <c>RemoveRange</c>, raising a remove notification rather than a reset.
    /// </summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="src">The observable list to empty.</param>
    public static void RemoveAll<TKey, TValue>(this ObservableList<KeyValuePair<TKey, TValue>> src)
    {
        src.RemoveRange(0, src.Count);
    }

    /// <summary>
    /// Removes all items from <paramref name="src"/> one by one from the end.
    /// </summary>
    /// <typeparam name="T">The buffer item type.</typeparam>
    /// <param name="src">The observable ring buffer to empty.</param>
    public static void RemoveAll<T>(this ObservableRingBuffer<T> src)
    {
        while (src.Count > 0)
        {
            src.RemoveLast();
        }
    }

    /// <summary>
    /// Removes all items from <paramref name="src"/> one by one from the end.
    /// </summary>
    /// <typeparam name="T">The buffer item type.</typeparam>
    /// <param name="src">The fixed-size observable ring buffer to empty.</param>
    public static void RemoveAll<T>(this ObservableFixedSizeRingBuffer<T> src)
    {
        while (src.Count > 0)
        {
            src.RemoveLast();
        }
    }

    /// <summary>
    /// Pops all items from <paramref name="src"/> using <c>PopRange</c>.
    /// </summary>
    /// <typeparam name="T">The stack item type.</typeparam>
    /// <param name="src">The observable stack to empty.</param>
    public static void PopAll<T>(this ObservableStack<T> src)
    {
        src.PopRange(src.Count);
    }

    /// <summary>
    /// Dequeues all items from <paramref name="src"/> using <c>DequeueRange</c>.
    /// </summary>
    /// <typeparam name="T">The queue item type.</typeparam>
    /// <param name="src">The observable queue to empty.</param>
    public static void DequeueAll<T>(this ObservableQueue<T> src)
    {
        src.DequeueRange(src.Count);
    }

    #endregion
}
