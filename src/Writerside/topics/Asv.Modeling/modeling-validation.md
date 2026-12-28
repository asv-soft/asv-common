# Validation

Use `ValidationGroup` to decide whether an operation such as saving a connection is allowed. Use
`ValidationController<TBase>` when the decision also depends on which nodes belong to a [model tree](modeling-tree.md).
Both expose `IsValid` as an R3 `ReadOnlyReactiveProperty<bool>` and work without Avalonia.

An empty group is valid. Every active registration must pass for the group to be valid.
Read `IsValid.CurrentValue` for a single decision or subscribe to `IsValid` to follow changes.

Rules must only read the values they check. Never change the model or trigger another check
from inside a rule. A nested check can finish first and the outer rule can overwrite its result.
Normalize input before validation. See the section on notification order below for corrections
made by an `IsValid` subscriber.

| Task | Method |
| --- | --- |
| Define rules for a reactive property | `RegisterFor(property).AddRule(...)` |
| Validate a whole object on demand or on a signal | `RegisterFor(ValidationSource.CreateFor(model).WhenChanged(changes))` |
| Observe errors from a validator you want to keep | `group.AddRule(property.ObserveValidity())` |
| Track a stream of results or a condition across fields | `AddRule(...)` |

## Define rules for a property

`RegisterFor` returns an `IValidationRegistration<T>`. Each `AddRule` appends a condition.
The registration checks conditions in order and stops at the first failure. The group receives
one result for the whole set. The property's runtime type determines how the rules run.

- A `BindableReactiveProperty<T>` uses its native R3 validator, even through a
  `ReadOnlyReactiveProperty<T>` reference. The first failure appears in the property's errors.
- Other reactive properties use the group's rules on subsequent changes. A new registration
  starts valid. Each group can check the same property independently.

If a registered rule throws during a change or `ForceValidate()`, the check fails and skips the
remaining rules. The strategy receives an `UnknownValidationException` in the result with the
original exception in `InnerException`. A bindable property displays a generic localized message.
Return a failed `ValidationResult` with a custom message for errors the user can correct.

If a property already uses R3 validation through data annotations, use `group.AddRule(property.ObserveValidity())`.
R3 gives the existing annotation context priority and skips the delegate installed by `RegisterFor`.

```c#
using System;
using Asv.Common;
using Asv.Modeling;
using R3;

using var group = new ValidationGroup();
using var name = new BindableReactiveProperty<string>("");
using var rules = group.RegisterFor(name)
    .AddRule(text => string.IsNullOrWhiteSpace(text)
        ? ValidationResult.FailAsNullOrWhiteSpace
        : ValidationResult.Success)
    .AddRule(text => !text.Contains('/'))
    .ForceValidate();

Console.WriteLine(group.IsValid.CurrentValue);
name.Value = "Serial";
Console.WriteLine(group.IsValid.CurrentValue);
```

The example prints `False` and then `True`. Neither `RegisterFor` nor `AddRule` runs validation.
Call `ForceValidate()` to check the current value immediately or wait for the next value change.
Use a `ValidationResult` to supply a specific error message. A boolean predicate that returns `false`
produces a generic error.

### Replace or clear rules

Call `AddRule` on the existing registration to extend it. Call `RegisterFor` again with the same
property or object instance to replace all its rules in this group. The last result remains in effect
until the next check or a new report from the source. Disposing the old registration has no effect.
Calling `AddRule` or `ForceValidate` on it throws `ObjectDisposedException`.
If unsubscribing the old source registers the same object
again, that last registration takes precedence.

Replacement detaches the previous registration before subscribing to the new source. If that
subscription throws, the exception reaches the caller and the previous rules stay detached.
The group can become valid because the failed registration no longer contributes an error.
Handle the setup failure before using `IsValid` to decide whether to save.

Calling `group.RegisterFor(name)` alone installs an empty set of rules. Existing errors remain visible
until the next check. An empty set passes, so `group.RegisterFor(name).ForceValidate()` clears those
errors immediately.

Disposing a registration, disposing its group, or completing the property releases the
registration's rules. A bindable property keeps its current errors until the next check.
If the original native validator is still installed, it now has no rules and the next check
passes. Disposing an older registration leaves a replacement validator untouched.

R3 stores one delegate validator per bindable property. If multiple groups observe the same
field, configure it in one group and use `group.AddRule(field.ObserveValidity())` in the others.

Use one validation strategy per bindable field. Registering `field` directly installs a native
validator and immediately reads `HasErrors`. Wrapping the same field in
`ValidationSource.CreateFor(field)` uses the same registration key but checks the object
independently. The wrapper leaves the native validator and its errors in place, so the group's
result can disagree with the field. Switching back to direct registration immediately uses
the field's current errors.

## Validate a whole object

Use `ValidationSource.CreateFor(model)` to wrap an existing reference type. The rules receive
the model itself. With no change streams, call `ForceValidate()` whenever you want to check it.

Chain `WhenChanged` calls to request a check when any of several streams emits. The streams can
carry different types. Each notification tells the registration to read the current model.

```c#
using System;
using Asv.Modeling;
using R3;

using var group = new ValidationGroup();
using var start = new ReactiveProperty<int>(5);
using var end = new ReactiveProperty<int>(2);
var interval = new Interval(start, end);
var source = ValidationSource.CreateFor(interval)
    .WhenChanged(start)
    .WhenChanged(end);

using var rules = group.RegisterFor(source)
    .AddRule(value => value.Start.CurrentValue < value.End.CurrentValue)
    .ForceValidate();

Console.WriteLine(group.IsValid.CurrentValue);
end.Value = 10;
Console.WriteLine(group.IsValid.CurrentValue);

sealed record Interval(ReadOnlyReactiveProperty<int> Start, ReadOnlyReactiveProperty<int> End);
```

The interval initially fails, so the group prints `False`. Changing the end to 10 makes it print
`True`. The wrapper subscribes to nothing itself. Each registration captures the streams configured
at that point and ignores values replayed during subscription. Later calls to `WhenChanged` affect
future registrations only. Tracking ends when all streams complete successfully or one fails.

If `WhenChanged(loaded.Take(1))` is the only change stream and `loaded` first emits after
you add the rules, the model is checked once. `Take(1)` then completes, removing the
registration and any failure it just reported from the group.

> If `loaded` is a `ReactiveProperty<bool>`, it emits its current value during `RegisterFor`.
> Even `false` counts as the first value for `Take(1)`. The registration skips the initial
> check, but the stream still completes. If this is the only stream, the registration is
> already disposed when `RegisterFor` returns, so the chained `AddRule` throws
> `ObjectDisposedException`.
> {style="warning"}

To keep the result of a one-time check, register the model without a change stream,
add the rules, and call `ForceValidate()` when loading finishes.

### Validate a model that raises PropertyChanged

For an `INotifyPropertyChanged` model, use `WhenAnyPropertyChanged()` to check the model on
every notification from the root object. To select individual properties, chain calls such
as `WhenPropertyChanged(x => x.Port).WhenPropertyChanged(x => x.Enabled)`.

For a child property, pass two inline selectors, one per level. Both objects must implement
`INotifyPropertyChanged`. The first selector reads the current child when tracking starts
and when the parent reports a change to that property. The second identifies the child's
property to observe. The child can be null.

As in R3, the compiler supplies the selector text via `CallerArgumentExpression`. Use a simple
property access in each lambda. The name comes from the text after the last dot. A single
selector such as `x => x.Connection.Port` would track `Port` on the root. Computed expressions
and delegate variables can silently select an incorrect name.

```c#
using System;
using System.ComponentModel;
using Asv.Modeling;

var settings = new Settings();
var source = ValidationSource.CreateFor(settings)
    .WhenPropertyChanged(x => x.Connection, c => c.Port)
    .WhenPropertyChanged(x => x.Connection, c => c.Enabled);
using var group = new ValidationGroup();
using var rules = group.RegisterFor(source)
    .AddRule(x => x.Connection is { } c && (!c.Enabled || c.Port is >= 1 and <= 65535))
    .ForceValidate();

Console.WriteLine(group.IsValid.CurrentValue);
settings.Connection = new Endpoint();
settings.Connection.Port = 8080;
Console.WriteLine(group.IsValid.CurrentValue);

sealed class Settings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Endpoint? Connection
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Connection)));
        }
    }
}

sealed class Endpoint : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        }
    } = true;

    public int Port
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Port)));
        }
    }
}
```

The initial check prints `False` because the connection is missing. Setting the port to 8080
makes the group print `True`. Replacing or clearing `Connection` detaches the previous endpoint
and requests a check. A replacement endpoint starts reporting changes before that check runs.

The two selectors share one handler on the root and one on the current connection. Repeated
selectors and global notifications with a null or empty property name trigger one check per
event. You can chain `WhenChanged` to include external signals. Disposing or replacing the
registration detaches both handlers.

### Implement a validation source on a model

If the model already knows when its rules need a new check, it can implement
`IValidationSource<T>` directly. Return `this` from `Source` and expose a stream of requests.

```c#
using System;
using Asv.Modeling;
using R3;

using var group = new ValidationGroup();
using var port = new ReactiveProperty<int>(0);
var settings = new Settings(port);
using var rules = group.RegisterFor(settings)
    .AddRule(value => value.Port is >= 1 and <= 65535)
    .ForceValidate();

Console.WriteLine(group.IsValid.CurrentValue);
port.Value = 8080;
Console.WriteLine(group.IsValid.CurrentValue);

sealed class Settings(ReadOnlyReactiveProperty<int> port) : IValidationSource<Settings>
{
    public int Port => port.CurrentValue;
    public Settings Source => this;
    public Observable<Unit> ValidationRequested => port.AsUnitObservable();
}
```

The group prints `False` and then `True`. It identifies a registration by the reference returned
from `Source`. Registering a new wrapper around the same instance replaces the previous rules,
including rules registered directly on the model.

For objects and ordinary reactive properties, a rule exception or a recoverable stream error
blocks validation until a check succeeds or the registration ends.

To integrate another validation mechanism, pass a source key and a dedicated
`IValidationStrategy<T>` to `group.RegisterFor(key, strategy)`. The group subscribes once to
`Observe(validate)`. The strategy calls `validate` with the value to check and reports validity
through that subscription, including when the caller requests `ForceValidate()`.

## Combine independent rules

```c#
using System;
using Asv.Modeling;
using R3;

using var host = new ReactiveProperty<string>("");
using var port = new ReactiveProperty<int>(0);
using var connection = new ValidationGroup();
using var hostRule = connection.AddRule(host, value => !string.IsNullOrWhiteSpace(value));
using var portRule = connection.AddRule(port, value => value is >= 1 and <= 65535);
using var changes = connection.IsValid.Subscribe(valid => Console.WriteLine(valid));

host.Value = "localhost";
port.Value = 8080;
```

The subscription prints `False` initially. Entering a host leaves the port invalid, so the next output
is `True` only after the port changes to 8080.

`group.AddRule` accepts a stream of booleans or `Asv.Common.ValidationResult` values. The overloads in
`ValidationMixin` also accept a stream of inputs and a function returning either type. A validation result
contributes its `IsSuccess` flag. Keep error messages on the source that produced them.

Each `group.AddRule` call returns an independent `IDisposable` registration, even when two rules use the same source.
To combine groups explicitly, register one group's validity with another using `form.AddRule(connection.IsValid)`.

Separate registrations update independently, even when they share the same source. Updates are not atomic.
For example, suppose you register `value > 0` first and `value < 2` second. When the value jumps from 0 to 2,
the first rule passes before the second rule fails. Subscribers can briefly see `true` even though both
endpoints are invalid. Combine the conditions in one rule when they must be evaluated together,
such as `group.AddRule(input, value => value is > 0 and < 2)`.

| Rule state | Effect on the group |
| --- | --- |
| Still waiting for the first value after subscription | Blocks validation. |
| Latest value passes | Allows the group to become valid if all other rules pass. |
| Latest value fails or the source reports `OnErrorResume` | Blocks validation until a passing value arrives or the registration ends. |
| Source completes with success or failure, or the registration is disposed | Removes this rule and recomputes validity from the remaining rules. |

## Track existing field errors

`field.ObserveValidity()` returns an `Observable<bool>` that you can subscribe to directly or pass to
`group.AddRule`. Each subscription reads `HasErrors` immediately and listens for
`ErrorsChanged` without replacing the validator. A recoverable error (`OnErrorResume`) in the property's
value stream has no effect on validity while `HasErrors` stays unchanged. If the initial value needs
validation, run it before registration.

```c#
using System;
using Asv.Modeling;
using R3;

using var host = new BindableReactiveProperty<string>("");
host.EnableValidation(value => string.IsNullOrWhiteSpace(value) ? new Exception("Host required") : null);
host.ForceValidate();

using var connection = new ValidationGroup();
using var registration = connection.AddRule(host.ObserveValidity());
Console.WriteLine(connection.IsValid.CurrentValue);
host.Value = "localhost";
Console.WriteLine(connection.IsValid.CurrentValue);
```

The existing error makes the first result `False`. Correcting the host changes it to `True`.
For a boolean field, choose the method by what the value means. A checkbox set to `false` with no errors
passes `group.AddRule(field.ObserveValidity())`. Use `group.AddRule(field)` if the checkbox must be checked.

The declared type of the argument determines the registration lifetime.

- Passing a `BindableReactiveProperty<T>` directly ends tracking when the property completes.
- Passing an `INotifyDataErrorInfo` or `IBindableReactiveProperty` uses the event-based overload.
  Dispose the registration when removing the field. Disposing the field alone leaves the registration active.

## Propagate validity through a tree

`ValidationController<TBase>` extends `ValidationGroup`. Each node implements `ISupportValidation` and
`ISupportParentChange<TBase>`. The controller reads the initial `Parent` and follows `ParentChanged`,
registering its own `IsValid` as a rule on the current parent. The parent needs no child enumeration.

In this example a settings page contains a connection editor. The editor tracks a required host on a child node.

```c#
using System;
using Asv.Modeling;
using R3;

using var page = new Node();
using var editor = new Node();
using var endpoint = new Node();
using var host = new ReactiveProperty<string>("");
using var rule = endpoint.Validation.AddRule(host, value => !string.IsNullOrWhiteSpace(value));

endpoint.SetParent(editor);
editor.SetParent(page);
Console.WriteLine(page.Validation.IsValid.CurrentValue);

editor.Validation.StopPropagation();
Console.WriteLine(page.Validation.IsValid.CurrentValue);
Console.WriteLine(editor.Validation.IsValid.CurrentValue);

sealed class Node : ISupportParentChange<Node>, ISupportValidation, IDisposable
{
    private readonly Subject<Node?> _parentChanged = new();

    public Node() => Validation = new ValidationController<Node>(this);

    public IValidationController Validation { get; }
    public Node? Parent { get; private set; }
    public Observable<Node?> ParentChanged => _parentChanged;

    public void SetParent(Node? parent)
    {
        Parent = parent;
        _parentChanged.OnNext(parent);
    }

    public void Dispose()
    {
        Validation.Dispose();
        _parentChanged.Dispose();
    }
}
```

The page initially reports `False` because the attached subtree already has an empty host.
After `StopPropagation()`, the page reports `True` and the editor still reports `False`.
The page can now save its own settings while the editor waits for a valid host.

Choose the operation that matches the lifetime of the editor.

| Operation | Effect |
| --- | --- |
| `editor.SetParent(null)` | Detaches the subtree. Its rules stay active and a later attachment propagates its current validity again. |
| `editor.SetParent(otherPage)` | Moves the subtree directly. The new parent starts tracking it before the old parent stops. |
| `editor.Validation.StopPropagation()` | Keeps the tree intact and permanently stops propagation to current and future parents. Local rules and descendants still count toward the editor's validity. |

> When you move an invalid subtree directly between branches outside a validation update,
> a shared ancestor stays invalid throughout the move if the subtree remains invalid and
> both branches propagate its validity to that ancestor.
>
> If you call `SetParent` from an `IsValid` callback, the shared ancestor may briefly report
> `true`. For example, the new parent may still be publishing `true` when the old parent stops
> tracking the subtree. The new parent publishes `false` only after its current notification
> finishes. To avoid this gap, let the operation that triggered the notification finish
> before moving the subtree. For example, call `SetParent` on the line after the field assignment.
> {style="warning"}

## Lifetime and notification order

Disposing a registration detaches its subscription before the group publishes the resulting
validity change. The owner must dispose the group or controller to release
all remaining registrations. When `ParentChanged` completes, the controller continues to track its rules
and propagate validity to the last attached parent, if any. The caller owns the input sources and any
subscriptions to `IsValid`.

If a registration throws during `Dispose()` or `DisposeAsync()`, the group still attempts to
dispose every remaining registration. Once base cleanup succeeds, the group throws an
`AggregateException` containing all registration failures, even if only one failed.

> Subscriptions to streams passed to `WhenChanged` must dispose without throwing.
> Within a single registration, R3's `CompositeDisposable` stops at the first exception,
> so later subscriptions may remain attached. This also applies when `RegisterFor` rolls
> back earlier subscriptions after a later `Subscribe()` fails. In that case, a disposal
> exception can mask the original subscription error.
> {style="warning"}

Run registration, source notifications, parent changes, and disposal sequentially on one thread.

> When you call `group.IsValid.Subscribe(...)`, R3 delivers the current value before attaching
> the new subscriber. If the initial callback receives `false` and fixes the last invalid field,
> the subscriber may receive only `false` even though `group.IsValid.CurrentValue` is now `true`.
> To observe both values, make the correction after `Subscribe()` returns.
> {style="warning"}

When you register a source, the group waits for the source subscription to finish before publishing
any change in validity. This lets an existing `IsValid` subscriber correct a field synchronously,
including when a subtree attaches.

If an existing subscriber changes a field or removes a rule during a notification, the group
finishes that notification before publishing the latest validity. It may skip intermediate states.
Synchronous corrections must reach a stable state. Cyclic dependencies between rules are unsupported.

This ordering applies only to the group's notifications. If a source can deliver nested updates out of order,
defer writes until it finishes notifying its observers. Let controller construction and each parent change
finish before moving the node again.
