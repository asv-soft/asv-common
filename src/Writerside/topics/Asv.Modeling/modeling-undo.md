# Undo

The undo layer records user-visible model changes and replays them later as undo or redo operations. It is built on top of three lower-level ideas from `Asv.Modeling`: routed events, navigation paths, and serializable change payloads.

The main idea is to separate change publication from history ownership. A node owns the local logic needed to undo and redo its own changes, but a root-level history owns the stacks, persistence, and commands.

## Core Types

```mermaid
flowchart LR
    Node["ISupportUndo&lt;TBase&gt;<br/>Undo"]
    Controller["IUndoController<br/>Register(changeId)<br/>SuppressChangePublication()"]
    Sink["IUndoChangeSink&lt;TChange&gt;<br/>Publish(change)"]
    Handler["IUndoChangeHandler<br/>Create()<br/>Undo(change)<br/>Redo(change)"]
    Event["UndoEvent&lt;TBase&gt;<br/>Bubble<br/>ChangeId<br/>UndoChange"]
    HistoryOwner["ISupportUndoHistory&lt;TBase&gt;<br/>UndoHistory"]
    History["IUndoHistory&lt;TBase&gt;<br/>Undo / Redo commands<br/>UndoStack / RedoStack<br/>UndoAsync() / RedoAsync()"]
    Store["IUndoHistoryStore<br/>snapshots<br/>serialized payloads"]

    Node --> Controller
    Controller --> Sink
    Controller --> Handler
    Sink --> Event
    Event --> History
    HistoryOwner --> History
    History --> Store
```

| Type | Responsibility |
| --- | --- |
| `ISupportUndo<TBase>` | Inherits `ISupportRoutedEvents<TBase>` and `ISupportNavigation<TBase>` and exposes `IUndoController Undo`. |
| `IUndoController`, `UndoController<TBase>` | Registers local undo handlers by ID, suppresses publication, and publishes `UndoEvent<TBase>`. |
| `IUndoChangeSink<TChange>` | Publishes a typed change, supports sink-scoped suppression, and unregisters on disposal. |
| `IUndoChangeHandler` | Creates an empty `IUndoChange` for deserialization and executes `Undo(...)` and `Redo(...)`. |
| `IUndoChange`, `IValueUndoChange<T>`, `ChangeOperation` | Core serializable change contracts and logical operation enum (`Update`, `Create`, `Read`, `Delete`). |
| `UndoEvent<TBase>` | Bubbles a published change and `ChangeId` to the history owner. |
| `ISupportUndoHistory<TBase>` | Inherits `ISupportRoutedEvents<TBase>` and `ISupportNavigation<TBase>` and exposes `IUndoHistory<TBase> UndoHistory`. |
| `IUndoHistory<TBase>`, `UndoHistory<TBase>` | Maintains `UndoStack`/`RedoStack`, exposes `Undo`/`Redo` `ReactiveCommand`s, and executes `UndoAsync()`/`RedoAsync()`. |
| `IUndoSnapshot` | Describes a history entry by target `Path` and `ChangeId`. |
| `IUndoHistoryStore`, `JsonUndoHistoryStore`, `NullUndoHistoryStore` | Persists stack snapshots and serialized change payloads (or provides a no-op stub). |

## Publishing Flow

When a model member changes, its sink publishes a serializable `IUndoChange`. The controller wraps it in `UndoEvent<TBase>` and raises that event with `RoutingStrategy.Bubble`.

```mermaid
sequenceDiagram
    participant Property as Model member
    participant Sink as IUndoChangeSink
    participant Controller as UndoController
    participant Events as Routed events
    participant History as UndoHistory
    participant Store as IUndoHistoryStore

    Property->>Sink: Publish(change)
    Sink->>Controller: OnNext(changeId, change)
    Controller->>Events: Rise UndoEvent(changeId, change)
    Events->>History: Bubble to root handler
    History->>History: Create snapshot(path, changeId)
    History->>History: Push undo stack
    History->>History: Clear redo stack
    History->>Store: Queue SaveChange(snapshot, change)
```

The history computes the relative path from the history root to the event sender (using `SupportIdMixin.GetPathFrom`) and stores that path in the snapshot. That path is later used with `NavigationMixin.NavigateByPath` to locate the same node when undo or redo is executed.

On construction, `UndoHistory<TBase>` loads persisted stacks from its `IUndoHistoryStore`. It serializes `SaveChange` calls onto a sequential background queue and flushes pending saves before `UndoAsync()`, `RedoAsync()`, and disposal. On disposal, it persists both stacks via `SaveUndoRedo` and disposes the owned store.

`Undo` and `Redo` are `ReactiveCommand` instances whose `CanExecute` state tracks whether `UndoStack` or `RedoStack` is non-empty.

## Undo Flow

```mermaid
sequenceDiagram
    participant User
    participant History as UndoHistory
    participant Store as IUndoHistoryStore
    participant Root
    participant Target as Target node
    participant Handler as IUndoChangeHandler

    User->>History: UndoAsync()
    History->>History: Flush pending saves
    History->>History: Pop undo snapshot
    History->>Root: NavigateByPath(snapshot.Path)
    Root-->>History: Target node
    History->>Target: Undo[snapshot.ChangeId]
    Target-->>History: Handler
    History->>Handler: Create()
    History->>Store: LoadChange(snapshot, change)
    History->>Handler: Undo(change)
    History->>History: Push redo stack
```

Redo is symmetric: the history pops from `RedoStack`, loads the same change payload, calls `handler.Redo(change)`, and pushes the snapshot back to `UndoStack`.

If execution fails, the snapshot is pushed back to the stack it came from so history state is not lost.

## Change Payloads

Undo changes are serializable objects. Every change implements `IUndoChange`:

```mermaid
flowchart TD
    IUndoChange["IUndoChange<br/>Serialize(writer)<br/>Deserialize(data)"]
    IValue["IValueUndoChange&lt;T&gt;<br/>Operation<br/>OldValue / NewValue"]
    Value["ValueUndoChange&lt;T&gt;<br/>Operation<br/>OldValue / NewValue"]
    Collection["CollectionUndoChange&lt;T&gt;<br/>Operation<br/>OldItems / NewItems<br/>OldStartingIndex / NewStartingIndex"]
    KeyValue["KeyValueUndoChange&lt;TKey, TValue&gt;<br/>Operation<br/>Key<br/>OldValue / NewValue"]

    IUndoChange --> IValue
    IValue --> Value
    IValue --> Collection
    IValue --> KeyValue
```

| Change type | Use case |
| --- | --- |
| `IValueUndoChange<T>` | Common contract with `Operation`, `OldValue`, and `NewValue` implemented by the built-in value, collection, and key-value change structs. |
| `ValueUndoChange<T>` | A single value changed from old value to new value. |
| `CollectionUndoChange<T>` | An observable list item or range was added, removed, or replaced (`From(...)` supports `Add`, `Remove`, and `Replace`, throwing `NotSupportedException` for unsupported actions such as `Move` or `Reset`). |
| `KeyValueUndoChange<TKey, TValue>` | A keyed value changed. |

`ChangeOperation` describes the logical operation: `Update`, `Create`, `Read`, or `Delete`. All three built-in change structs serialize with MessagePack (`[DataContract]` / `[DataMember]`), so stored value types must be MessagePack-serializable (or mapped through converters such as `TrackProperty<TView, TStore>`).

## Registration Patterns

Register a member with `IUndoController.Register(...)` (or the synchronous / `new()` convenience overloads in `UndoControllerMixin`) when custom undo/redo behavior is needed. Registering a duplicate ID on the same `UndoController<TBase>` throws `UndoException`. Disposing the returned `IUndoChangeSink<TChange>` unregisters the handler.

```c#
var sink = Undo.Register<ValueUndoChange<string>>(
    "Title",
    change => Title.Value = change.OldValue,
    change => Title.Value = change.NewValue
);
sink.AddTo(ref DisposableBag);
```

For common value and collection cases, use `ValueUndoChangeMixin` and `CollectionUndoChangeMixin`:

```c#
Undo.TrackProperty(nameof(Title), Title).AddTo(ref DisposableBag);
Undo.Create(nameof(Items), Items).AddTo(ref DisposableBag);
```

- `TrackProperty` (`ValueUndoChangeMixin`) subscribes pairwise to a `ReactiveProperty<T>` and publishes updates automatically; converter helpers (`TrackProperty<TView, TStore>` and `TrackGeoPointProperty`) handle types that are not directly MessagePack-serializable.
- `RegisterValue` + `PublishUpdate` (`ValueUndoChangeMixin`) simplify manual value registration and skip no-op `Update` changes when old and new values are equal.
- `Create` (`CollectionUndoChangeMixin`) subscribes to an `ObservableList<T>` and publishes add, remove, and replace operations.

## Suppression

Undo and redo operations must not create new history entries while applying previous state. Each registration automatically suppresses publication on its own sink while `Undo(...)` or `Redo(...)` runs.

Use `IUndoChangeSink<TChange>.SuppressChangePublication()` to mute a single registration without affecting other sinks on the same controller, or `IUndoController.SuppressChangePublication()` to mute all registrations on the controller:

```c#
using (Undo.SuppressChangePublication())
{
    Title.Value = restoredTitle;
    Items.Add(restoredItem);
}
```

Nested suppression scopes are supported on both sinks and controllers.

## Persistence

`UndoHistory<TBase>` delegates persistence to `IUndoHistoryStore`.

```mermaid
flowchart LR
    Snapshot["IUndoSnapshot<br/>Path<br/>ChangeId"]
    JsonStore["JsonUndoHistoryStore"]
    UndoFile["undo-stack.jsonl"]
    RedoFile["redo-stack.jsonl"]
    DataFile["&lt;Ulid&gt;.undo payload files"]
    Inline["small payload inline Base64"]

    JsonStore --> Snapshot
    JsonStore --> UndoFile
    JsonStore --> RedoFile
    JsonStore --> DataFile
    JsonStore --> Inline
```

`JsonUndoHistoryStore` stores undo and redo stacks as JSON lines (`JsonUndoSnapshot`). Serialized payloads up to `inMemoryThresholdBytes` (4 KB by default) are stored inline as Base64; larger payloads are written to separate `<Ulid>.undo` files referenced by `DataRefId`. On `LoadUndoRedo`, orphaned `.undo` files not referenced by either stack are deleted.

`NullUndoHistoryStore.Instance` is a no-op `IUndoHistoryStore` stub that does not persist stacks or store/restore serialized change payloads; it is not a functional in-memory history store for normal undo/redo replay.

## Design Rules

- Use stable `changeId` values. History restore depends on finding the same registration later.
- Keep `IUndoChange` payloads version-aware when stored data can outlive the running process.
- Register undo handlers on the node that owns the state being changed.
- Keep the history owner high enough in the tree to receive bubbled `UndoEvent<TBase>` events.
- Make undo callbacks apply old values and redo callbacks apply new values.
- Use suppression when restoring state, loading data, or applying a command that should not create history records.
- Dispose controller registrations and history with the owning model object.
