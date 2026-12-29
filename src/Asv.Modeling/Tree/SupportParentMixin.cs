using Asv.Common;
using ObservableCollections;
using R3;

namespace Asv.Modeling;

/// <summary>
/// Provides tree traversal and collection parent-synchronization helpers for <see cref="ISupportParent{TBase}"/> nodes.
/// </summary>
public static class SupportParentMixin
{
    /// <summary>
    /// Walks the <see cref="ISupportParent{TBase}.Parent"/> chain until reaching the topmost node.
    /// </summary>
    /// <typeparam name="T">The tree node type.</typeparam>
    /// <param name="src">The starting node.</param>
    /// <returns>The topmost ancestor whose <see cref="ISupportParent{TBase}.Parent"/> is <see langword="null"/>.</returns>
    public static T GetRoot<T>(this ISupportParent<T> src)
        where T : ISupportParent<T>
    {
        var root = src;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        return (T)root;
    }

    /// <summary>
    /// Returns the chain of nodes ordered from the topmost root down to <paramref name="src"/>.
    /// </summary>
    /// <typeparam name="T">The tree node type.</typeparam>
    /// <param name="src">The target node.</param>
    /// <returns>Nodes ordered from root to <paramref name="src"/>.</returns>
    public static IEnumerable<ISupportParent<T>> GetHierarchyFromRoot<T>(this T src)
        where T : ISupportParent<T>
    {
        if (src.Parent != null)
        {
            foreach (var ancestor in src.Parent.GetHierarchyFromRoot())
            {
                yield return ancestor;
            }
        }

        yield return src;
    }

    /// <summary>
    /// Assigns <paramref name="parent"/> to existing views in <paramref name="src"/> and updates parent
    /// references on add/remove notifications (reset/clear and replace actions are not observed).
    /// </summary>
    /// <typeparam name="TModel">The source model type.</typeparam>
    /// <typeparam name="TView">The view type supporting parent changes.</typeparam>
    /// <typeparam name="TBase">The tree node base type.</typeparam>
    /// <param name="src">The synchronized view whose items are owned by <paramref name="parent"/>.</param>
    /// <param name="parent">The parent node to assign to items in the view.</param>
    /// <returns>A disposable subscription that stops synchronizing future collection changes.</returns>
    public static IDisposable SetParent<TModel, TView, TBase>(
        this ISynchronizedView<TModel, TView> src,
        TBase parent
    )
        where TBase : class, ISupportParent<TBase>
        where TView : class, ISupportParentChange<TBase>
    {
        src.ForEach(item => item.SetParent(parent));
        var sub1 = src.ObserveAdd().Subscribe(x => x.Value.View.SetParent(parent));
        var sub2 = src.ObserveRemove().Subscribe(x => x.Value.View.SetParent(null));
        return Disposable.Combine(sub1, sub2);
    }

    /// <summary>
    /// Assigns <paramref name="parent"/> to existing views in <paramref name="src"/>, updates parent
    /// references on add/remove notifications (reset/clear and replace actions are not observed),
    /// and registers the subscriptions with <paramref name="dispose"/>.
    /// </summary>
    /// <typeparam name="TModel">The source model type.</typeparam>
    /// <typeparam name="TView">The view type supporting parent changes.</typeparam>
    /// <typeparam name="TBase">The tree node base type.</typeparam>
    /// <param name="src">The synchronized view whose items are owned by <paramref name="parent"/>.</param>
    /// <param name="parent">The parent node to assign to items in the view.</param>
    /// <param name="dispose">The composite disposable that owns the subscriptions.</param>
    /// <returns>The original <paramref name="src"/> view for fluent chaining.</returns>
    public static ISynchronizedView<TModel, TView> SetParent<TModel, TView, TBase>(
        this ISynchronizedView<TModel, TView> src,
        TBase parent,
        CompositeDisposable dispose
    )
        where TBase : class, ISupportParent<TBase>
        where TView : class, ISupportParentChange<TBase>
    {
        src.ForEach(item => item.SetParent(parent));
        src.ObserveAdd().Subscribe(x => x.Value.View.SetParent(parent)).DisposeItWith(dispose);
        src.ObserveRemove().Subscribe(x => x.Value.View.SetParent(null)).DisposeItWith(dispose);
        return src;
    }

    /// <summary>
    /// Assigns <paramref name="parent"/> to existing items in <paramref name="src"/> and updates parent
    /// references on add/remove notifications (reset/clear and replace actions are not observed).
    /// </summary>
    /// <typeparam name="TModel">The item type supporting parent changes.</typeparam>
    /// <typeparam name="TBase">The tree node base type.</typeparam>
    /// <param name="src">The observable collection whose items are owned by <paramref name="parent"/>.</param>
    /// <param name="parent">The parent node to assign to items in the collection.</param>
    /// <returns>A disposable subscription that stops synchronizing future collection changes.</returns>
    public static IDisposable SetParent<TModel, TBase>(
        this IObservableCollection<TModel> src,
        TBase parent
    )
        where TBase : class, ISupportParent<TBase>
        where TModel : class, ISupportParentChange<TBase>
    {
        src.ForEach(item => item.SetParent(parent));
        var sub1 = src.ObserveAdd().Subscribe(x => x.Value.SetParent(parent));
        var sub2 = src.ObserveRemove().Subscribe(x => x.Value.SetParent(null));
        return Disposable.Combine(sub1, sub2);
    }
}
