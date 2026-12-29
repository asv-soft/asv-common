# Routed Events

Routed events are the shared asynchronous messaging mechanism for model trees. A node raises a typed event, local handlers can process it, and the event controller routes the same event object through the tree according to its `RoutingStrategy`.

The main idea is to keep feature controllers loosely coupled. A leaf can publish an intent such as navigation, layout load/save, undo change, or root attachment, while the component that owns the behavior can handle it elsewhere in the tree.

## Core Types

```mermaid
flowchart LR
    Node["ISupportRoutedEvents&lt;TBase&gt;<br/>Parent<br/>GetChildren()<br/>Events"]
    Controller["IRoutedEventController&lt;TBase&gt;<br/>Owner<br/>Rise(event, cancel)<br/>Catch(handler)"]
    Event["AsyncRoutedEvent&lt;TBase&gt;<br/>Sender<br/>Strategy<br/>IsHandled"]
    Handler["RoutedEventHandler<br/>async ValueTask"]

    Node --> Controller
    Controller --> Event
    Controller --> Handler
    Handler -. can set .-> Handled["event.IsHandled = true"]
```

`ISupportRoutedEvents<TBase>` inherits `ISupportParent<TBase>` and `ISupportChildren<TBase>` because routing is tree-based. `RoutedEventController<T>` owns the handler list for one node and decides where the event goes after local handlers run; disposing it clears its handlers so later `Rise(...)` calls do not invoke handlers or propagate further.

## Routing Strategies

```mermaid
flowchart TD
    Root[Root]
    Parent[Parent]
    Node[Sender node]
    ChildA[Child A]
    ChildB[Child B]

    Root --> Parent --> Node
    Node --> ChildA
    Node --> ChildB

    Bubble[Bubble: sender to parent chain]
    Tunnel[Tunnel: current node to descendants]
    Direct[Direct: current node only]

    Node -.-> Bubble
    Bubble -.-> Parent
    Parent -.-> Root

    Node ==> Tunnel
    Tunnel ==> ChildA
    Tunnel ==> ChildB

    Node --- Direct
```

| Strategy | Direction | Typical use |
| --- | --- | --- |
| `Bubble` | Current node, then parent chain until the root. | A leaf asks an ancestor-level controller to handle a request. |
| `Tunnel` | Current node, then descendants depth-first. | A root or subtree owner notifies the whole subtree. |
| `Direct` | Current node only. | Local async notification without propagation. |

Handlers on the current node run sequentially in registration order before propagation. If a handler sets `IsHandled = true`, remaining handlers on the current node are skipped and routing stops (including remaining sibling branches during `Tunnel`). If a handler throws, the exception propagates to the caller and subsequent handlers and nodes do not run.

## Bubble Flow

Bubble events are used when a lower-level node publishes something that an owner higher in the tree should process. Navigation, layout, and undo use this pattern.

```mermaid
sequenceDiagram
    participant Leaf
    participant Parent
    participant Root
    participant RootHandler

    Leaf->>Leaf: Rise(new NavigateEvent(...))
    Leaf->>Leaf: Run local handlers
    Leaf->>Parent: Bubble to Parent.Events
    Parent->>Parent: Run local handlers
    Parent->>Root: Bubble to Root.Events
    Root->>RootHandler: Catch NavigateEvent handler
    RootHandler-->>Root: Handle event
```

Example event types:

- `NavigateEvent<TBase>` bubbles a navigation request to the navigation controller.
- `LoadLayoutEvent<TBase, TData>` bubbles to a layout manager to request saved data.
- `SaveLayoutEvent<TBase, TData>` bubbles saved layout data toward the store owner.
- `UndoEvent<TBase>` bubbles a published undo change into undo history.

## Tunnel Flow

Tunnel events move from the current node down through descendants. Root tracking uses this to update every node in an attached or detached subtree.

```mermaid
sequenceDiagram
    participant Root
    participant Parent
    participant Child

    Root->>Root: Rise(new RootAttachedEvent(...))
    Root->>Root: Run local handlers
    Root->>Parent: Tunnel to child
    Parent->>Parent: Run local handlers
    Parent->>Child: Tunnel to child
    Child->>Child: Run local handlers
```

`RoutedEventsMixin.Rise(...)` forwards directly to `source.Events.Rise(...)`. `RoutedEventsMixin.RiseBroadcast(...)` is a convenience method for tunnel events: it validates that the event uses `RoutingStrategy.Tunnel`, finds the root with `GetRoot()`, and starts routing from there.

## Handling Events

Register handlers through `Events.Catch(...)`. The returned `IDisposable` unregisters the handler.

```c#
sealed class CloseRequestedEvent<T>(T sender)
    : AsyncRoutedEvent<T>(sender, RoutingStrategy.Bubble)
    where T : ISupportRoutedEvents<T>;

var subscription = owner.Events.Catch<CloseRequestedEvent<IViewModel>>(
    async (node, e, cancel) =>
    {
        await CloseAsync(node, cancel);
        e.IsHandled = true;
    }
);
```

Use the typed overloads (`RoutedEventHandler<TBase, TEvent>` for async handlers, or `Action<TEvent>` for synchronous ones) when the handler only cares about one event type. Use the base `RoutedEventHandler<TBase>` overload for infrastructure that needs to observe several event types.

## Design Rules

- Keep event payloads small and immutable except for explicit result fields such as `IsLoaded`.
- Set `IsHandled` only when the handler fully owns the event and propagation must stop.
- Prefer `Bubble` for requests that need an ancestor service.
- Prefer `Tunnel` for subtree state notifications.
- Pass `CancellationToken` through handlers and `Rise(...)` calls.
- Dispose handler subscriptions with the owning controller or view model.
