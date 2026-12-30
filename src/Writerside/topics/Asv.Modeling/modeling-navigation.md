# Navigation

The navigation layer selects a node inside an `Asv.Modeling` tree by a stable path. It provides typed identifiers, path parsing/formatting, routed navigation requests, selected-state tracking, backward/forward stacks, and optional persistence for navigation history.

The main idea is that navigation is path-based rather than reference-based. A UI or controller can request a `NavPath`, and the root navigation controller resolves that path through the current tree by asking each node to navigate to the next `NavId`.

## Core Types

```mermaid
flowchart LR
    Id["NavId<br/>TypeId<br/>Args"]
    Args["NavArgs<br/>key=value pairs"]
    Path["NavPath<br/>ordered NavId segments"]
    Node["ISupportNavigation&lt;TBase&gt;<br/>Id<br/>Navigate(id)"]
    Root["INavigationRoot&lt;TBase&gt;<br/>Navigation"]
    Controller["INavigationController&lt;TBase&gt;<br/>SelectedControl<br/>SelectedPath<br/>BackwardStack<br/>ForwardStack"]
    Event["NavigateEvent&lt;TBase&gt;<br/>Bubble<br/>Path"]
    Store["INavigationStore<br/>Load stacks<br/>Save stacks"]

    Id --> Args
    Path --> Id
    Node --> Id
    Root --> Controller
    Controller --> Path
    Event --> Path
    Controller --> Store
```

| Type | Responsibility |
| --- | --- |
| `NavId` | Stable segment identifier with a type ID and optional URL-encoded `NavArgs`. |
| `NavArgs` | Ordered key/value arguments used inside a `NavId`. |
| `NavPath` | Ordered path of `NavId` segments from root to target. |
| `ISupportNavigation<TBase>` | Inherits `ISupportId<NavId>` and resolves a direct child by `NavId`. |
| `INavigationRoot<TBase>` | Exposes `INavigationController<TBase> Navigation` on a navigation tree root. |
| `NavigateEvent<TBase>` | Bubbles a navigation request (`Path`) toward the root controller. |
| `INavigationController<TBase>`, `NavigationController<TBase>` | Maintains selected node, selected path, `GoTo(...)`, `ForceSelect(...)`, and backward/forward history; the default controller requires `ISupportNavigation<TBase>` and `ISupportRoutedEvents<TBase>`. |
| `INavigationStore`, `NavigationStore` | Persists backward and forward navigation stacks (default implementation writes `navigation.forward.txt` and `navigation.backward.txt`). |

## Identifiers And Paths

`NavId` is the stable address of one node level. The `TypeId` allows letters, digits, `.`, `_`, and `-`, and equality compares `TypeId` case-insensitively (`OrdinalIgnoreCase`). Optional `NavArgs` are encoded after `?`.

`NavArgs` stores ordered key/value pairs separated by `&` and `=`, with keys restricted to letters, digits, `_`, and `-`. Unlike `NavId.TypeId`, `NavArgs` equality is case-sensitive (`Ordinal`) and order-sensitive.

```plain text
file.item?path=C%3A%5CTemp%5CMy+File.txt
```

`NavPath` joins `NavId` segments with `/`:

```plain text
root/folder?name=read+me/file.item?path=C%3A%5CTemp%5CFile.txt
```

```mermaid
flowchart LR
    Root["root"]
    Folder["folder?name=read+me"]
    File["file.item?path=..."]
    Path["NavPath<br/>root/folder/file.item"]

    Root --> Folder --> File
    Root -. segment .-> Path
    Folder -. segment .-> Path
    File -. segment .-> Path
```

Use `NavId.GenerateByHash(...)` (or `GenerateByHashAsString(...)`) when a stable identifier must be derived from domain data. Use `NavId.GenerateRandomAsString(...)` only when persistence and restore do not require deterministic IDs.

## Resolving A Path

Navigation resolution is incremental. The controller starts from its owner root and calls `Navigate(nextId)` on the current node for every next segment.

```mermaid
sequenceDiagram
    participant Caller
    participant Controller as NavigationController
    participant Root
    participant Folder
    participant File

    Caller->>Controller: GoTo(root/folder/file)
    Controller->>Root: validate first segment is root.Id
    Controller->>Root: Navigate(folder)
    Root-->>Controller: Folder
    Controller->>Folder: Navigate(file)
    Folder-->>Controller: File
    Controller->>Controller: ForceSelect(File)
```

`NavigationController<TBase>.GoTo(...)` expects a **root-inclusive** path whose first segment matches the controller owner's `Id` (throwing `ArgumentException` if the path is empty or starts with another ID), resolves segments starting from index `1`, calls `ForceSelect(...)`, and calls `Focus()` when the selected node implements `ISupportFocus`.

`NavigationMixin.NavigateByPath(...)` resolves a **relative** path from any `ISupportNavigation<TBase>` node: it returns the starting node when `path` is empty, and passes each segment starting at index `0` to `Navigate(...)`. Features such as [Undo](modeling-undo.md) use `NavigateByPath(...)` with paths produced by `SupportIdMixin.GetPathFrom(...)`.

## Routed Navigation Request

Most feature code should publish a navigation request instead of directly owning the controller. `NavigateEvent<TBase>` uses `RoutingStrategy.Bubble`, so any node can raise the event and the root controller can handle it.

```mermaid
sequenceDiagram
    participant Node
    participant Events as Routed events
    participant Root
    participant Controller as NavigationController

    Node->>Events: Rise NavigateEvent(path)
    Events->>Root: Bubble
    Root->>Controller: Catch NavigateEvent
    Controller->>Controller: GoTo(path)
    Controller->>Controller: Push previous path to BackwardStack
    Controller->>Controller: Clear ForwardStack
```

If the requested path is already selected, the controller ignores the event and does not modify history.

## Backward And Forward

The controller keeps browser-like navigation stacks:

```mermaid
flowchart TD
    Current["SelectedPath"]
    Backward["BackwardStack"]
    Forward["ForwardStack"]
    BackwardAsync["BackwardAsync()"]
    ForwardAsync["ForwardAsync()"]

    BackwardAsync -->|"pop previous"| Backward
    BackwardAsync -->|"push current"| Forward
    BackwardAsync -->|"GoTo(previous)"| Current

    ForwardAsync -->|"pop next"| Forward
    ForwardAsync -->|"push current"| Backward
    ForwardAsync -->|"GoTo(next)"| Current
```

When a routed `NavigateEvent<TBase>` succeeds, the previous non-empty `SelectedPath` is pushed to `BackwardStack` and `ForwardStack` is cleared. Calling `GoTo(...)` directly resolves and selects the target without modifying either stack (because `BackwardAsync()` and `ForwardAsync()` use `GoTo(...)` internally). When `BackwardAsync()` or `ForwardAsync()` fails, the popped path is pushed back to avoid losing history state.

On construction, `NavigationController<TBase>` selects its owner via `ForceSelect(owner)` and loads saved stacks from `INavigationStore`. `ForceSelect(node)` updates `SelectedControl` and computes `SelectedPath` using `GetPathFromRoot`; passing `null` is a no-op.

`Backward` and `Forward` are `ReactiveCommand` instances. Their `CanExecute` state follows the matching stack count.

## Persistence

`NavigationStore` persists stacks as text files in a storage directory:

```mermaid
flowchart LR
    Store["NavigationStore"]
    ForwardFile["navigation.forward.txt"]
    BackwardFile["navigation.backward.txt"]
    PathLine["one NavPath per line"]

    Store --> ForwardFile
    Store --> BackwardFile
    ForwardFile --> PathLine
    BackwardFile --> PathLine
```

On load, invalid or empty lines are skipped. On dispose, `NavigationController<TBase>` saves both stacks and clears them.

## Design Rules

- Keep `NavId` stable for nodes that need navigation history, layout, or undo restore.
- Make `Navigate(id)` resolve direct children only; path traversal is handled by the controller/mixin.
- Ensure controller paths start with the controller root ID.
- Raise `NavigateEvent<TBase>` for decoupled navigation requests.
- Use `ForceSelect(...)` only when selection changed outside normal navigation flow.
- Persist navigation stacks only when restoring back/forward state is useful for the user.
- If a selected node can receive focus, implement `ISupportFocus`.
