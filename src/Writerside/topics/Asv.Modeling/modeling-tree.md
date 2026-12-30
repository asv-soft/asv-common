# Tree

The tree layer is the structural foundation of `Asv.Modeling`. It gives model objects a parent-child relationship, helper methods for walking the hierarchy, and optional root tracking for features that should start only after a node is attached to an application root.

The main idea is deliberately small: a node does not need a heavy base class to participate in the model tree. It only needs to expose its parent, expose its children, and notify when its parent changes. Higher-level features such as routed events, navigation, layout, and undo build on top of that structure.

## Core Types

```mermaid
flowchart LR
    Parent["ISupportParent&lt;TBase&gt;<br/>Parent"]
    Children["ISupportChildren&lt;TBase&gt;<br/>GetChildren()"]
    ParentChange["ISupportParentChange&lt;TBase&gt;<br/>SetParent(parent)<br/>ParentChanged"]
    Routed["ISupportRoutedEvents&lt;TBase&gt;<br/>Events"]
    RootTracking["ISupportRootTracking&lt;TBase, TRoot&gt;<br/>RootTracking"]
    RootInterface["IRootTrackingController&lt;TRoot&gt;<br/>Root, Attached, Detached"]
    RootController["RootTrackingController&lt;TBase, TRoot&gt;"]

    ParentChange --> Parent
    Routed --> Parent
    Routed --> Children
    RootTracking --> RootInterface
    RootController --> RootInterface
    RootController -. requires .-> ParentChange
    RootController -. requires .-> Routed
    RootController -. requires .-> RootTracking
```

| Type | Responsibility |
| --- | --- |
| `ISupportParent<TBase>` | Exposes the current parent or `null` for a root or detached node. |
| `ISupportChildren<TBase>` | Enumerates direct children. |
| `ISupportParentChange<TBase>` | Allows parent changes and publishes `ParentChanged`. |
| `ISupportRoutedEvents<TBase>` | Combines tree access with routed event dispatch. |
| `ISupportRootTracking<TBase, TRoot>` | Exposes `IRootTrackingController<TRoot>` on a node (requires only `TRoot : TBase`). |
| `IRootTrackingController<TRoot>`, `RootTrackingController<TBase, TRoot>` | Tracks reactive `Root`, `Attached`, `Detached`, and `ExecuteWhenRootAttached(...)`; the default controller requires `ISupportParentChange<TBase>`, `ISupportRoutedEvents<TBase>`, and `ISupportRootTracking<TBase, TRoot>`. |

The contracts stay separate so a type can opt into only the tree behaviors it needs.

## Parent And Children

Tree ownership is usually maintained by the parent collection. When a child is added, the owner calls `SetParent(this)`. When it is removed, the owner calls `SetParent(null)`.

```mermaid
sequenceDiagram
    participant Parent
    participant Children as Children collection
    participant Child
    participant ParentChanged

    Parent->>Children: Add(child)
    Parent->>Child: SetParent(parent)
    Child->>ParentChanged: OnNext(parent)
    Parent->>Children: Remove(child)
    Parent->>Child: SetParent(null)
    Child->>ParentChanged: OnNext(null)
```

This keeps the relationship explicit and avoids hidden global state. A node can always answer two local questions:

- Who is my parent?
- Which direct children do I own?

Everything else is derived from those two relationships.

## Traversal Helpers

`SupportParentMixin` provides small helpers over the parent chain.

```mermaid
flowchart BT
    Leaf["Leaf"]
    Parent["Parent"]
    Root["Root"]

    Leaf --> Parent --> Root

    GetRoot["GetRoot()<br/>walk Parent until null"]
    Hierarchy["GetHierarchyFromRoot()<br/>Root, Parent, Leaf"]

    Leaf -.-> GetRoot
    Leaf -.-> Hierarchy
```

`GetRoot()` walks `Parent` until it finds the topmost node. `GetHierarchyFromRoot()` returns the path from the root to the current node.

There are also `SetParent(...)` helpers for `IObservableCollection<TModel>` and `ISynchronizedView<TModel, TView>` (including a fluent `CompositeDisposable` overload on `ISynchronizedView`). They assign the parent to existing items and keep parent references synchronized when items are added or removed.

When tree nodes also implement `ISupportId<TId>`, `SupportIdMixin` builds ID paths from the parent chain:

- `GetPathFromRoot<T, TId>()` returns IDs ordered from the topmost root down to the node.
- `GetPathFrom<T, TId>(parent)` returns IDs relative to a specific ancestor, excluding that ancestor's ID (returning an empty sequence when called on the ancestor itself, and throwing if the ancestor is not reachable).

[Navigation](modeling-navigation.md), [Layout](modeling-layout.md), and [Undo](modeling-undo.md) use `SupportIdMixin` to derive `NavPath` addresses from the tree.

## Root Tracking

Root tracking is the bridge between a plain parent-child tree and lifecycle-aware controllers. A node can observe when it becomes attached to a root, detached from a root, or moved under another root.

```mermaid
flowchart TD
    ParentChanged["ParentChanged"]
    Controller["RootTrackingController&lt;TBase, TRoot&gt;"]
    CheckSelf{"Owner is TRoot?"}
    CheckParent{"Parent is TRoot?"}
    CheckParentRoot{"Parent already tracks root?"}
    Attached["RootAttachedEvent&lt;TBase, TRoot&gt;<br/>Tunnel"]
    Detached["RootDetachedEvent&lt;TBase&gt;<br/>Tunnel"]
    RootProperty["RootTracking.Root<br/>ReadOnlyReactiveProperty&lt;TRoot?&gt;"]

    ParentChanged --> Controller
    Controller --> CheckSelf
    CheckSelf -- yes --> Attached
    CheckSelf -- no --> CheckParent
    CheckParent -- yes --> Attached
    CheckParent -- no --> CheckParentRoot
    CheckParentRoot -- yes --> Attached
    CheckParentRoot -- no --> Detached
    Attached --> RootProperty
    Detached --> RootProperty
```

The controller listens to `ParentChanged`, evaluates the initial `Parent` during construction, and raises tunnel routed events:

- `RootAttachedEvent<TBase, TRoot>` when the owner is the root, the parent is the root, or the parent already knows a root. If the owner is itself `TRoot` and already has a non-null parent, the controller throws `InvalidOperationException`.
- `RootDetachedEvent<TBase>` when no root can be resolved.

Because these events tunnel through descendants, an existing subtree can be attached later and every node in that subtree receives the same root update.

## Attach Subtree Flow

```mermaid
sequenceDiagram
    participant Root
    participant Parent
    participant Child
    participant RootTracking

    Root->>Parent: AddChild(parent)
    Parent->>RootTracking: ParentChanged(root)
    RootTracking->>Parent: Rise RootAttachedEvent(root)
    Parent->>Parent: Root = root
    Parent->>Child: Tunnel RootAttachedEvent(root)
    Child->>Child: Root = root
```

This is the behavior covered by root tracking tests:

- A root node tracks itself.
- A child tracks the root when attached directly to the root.
- An existing subtree tracks the root when the subtree is attached later.
- Detaching a subtree clears root tracking for every node in that subtree.

## Executing After Root Attachment

`IRootTrackingController<TRoot>` exposes a reactive `Root` property and convenience streams:

- `Attached` emits non-null root values.
- `Detached` emits when the node has no root (`null`).
- `ExecuteWhenRootAttached(...)` runs immediately if a root already exists and again on future attachments (supports both synchronous and asynchronous callbacks).

```c#
using var subscription = node.RootTracking.ExecuteWhenRootAttached(
    async (root, cancel) =>
    {
        await node.Layout.LoadAllAsync(cancel);
    }
);
```

This pattern is useful for controllers that cannot fully initialize until their node is part of a rooted tree. [Layout](modeling-layout.md) loading uses this approach so layout data is requested only after a node has an attached root.

## Design Rules

- Treat `SetParent(...)` as the single place where parent changes are published.
- Keep `GetChildren()` limited to direct children; traversal helpers derive hierarchy behavior.
- When maintaining observable child collections, use the `SetParent(...)` collection helpers to keep parent references synchronized.
- Use root tracking for behavior that depends on a complete rooted tree.
- Dispose root tracking and routed event subscriptions with the owning node or controller.
- Avoid cycles. The tree helpers assume that following `Parent` eventually reaches `null`.
