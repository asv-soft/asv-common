using System.ComponentModel;
using System.Runtime.CompilerServices;
using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationSourceTest
{
    [Fact]
    public void WhenAnyPropertyChanged_MultipleProperties_ObservesChangesUntilDisposal()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        var source = ValidationSource.CreateFor(model).WhenAnyPropertyChanged();
        var initiallySubscribed = model.HasSubscribers;
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.RegisterFor(source).AddRule(x => x.Port > 0 && x.Enabled);
        model.Raise(nameof(model.Port));
        model.Port = 80;
        model.Enabled = true;
        model.Raise(nameof(model.Enabled));
        registration.Dispose();

        // Assert
        Assert.False(initiallySubscribed);
        Assert.Equal([true, false, true], states);
        Assert.False(model.HasSubscribers);
    }

    [Fact]
    public void WhenAnyPropertyChanged_AddedAfterRegistration_AppliesOnceToFutureRegistrations()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        var source = ValidationSource.CreateFor(model).WhenPropertyChanged(x => x.Port);
        var calls = 0;
        bool Check(Endpoint _)
        {
            calls++;
            return true;
        }

        using var original = group.RegisterFor(source).AddRule(Check);

        // Act
        source.WhenAnyPropertyChanged().WhenPropertyChanged(x => x.Label);
        model.Raise(nameof(model.Label));
        var beforeReplacement = calls;
        using var replacement = group.RegisterFor(source).AddRule(Check);
        model.Raise(nameof(model.Label));
        model.Raise(nameof(model.Enabled));
        model.Raise(null);

        // Assert
        Assert.Equal(0, beforeReplacement);
        Assert.Equal(3, calls);
    }

    [Fact]
    public void WhenPropertyChanged_MixedSelectors_ValidatesOnlyMatchingAndGlobalNotifications()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        var source = ValidationSource
            .CreateFor(model)
            .WhenPropertyChanged(x => x.Port)
            .WhenPropertyChanged(x => x.Label)
            .WhenPropertyChanged(x => x.Port);
        var values = new List<int>();
        using var registration = group
            .RegisterFor(source)
            .AddRule(x =>
            {
                values.Add(x.Port);
                return x.Port > 0;
            });

        // Act
        model.Raise(nameof(model.Enabled));
        model.Port = 1;
        model.Raise(nameof(model.Port));
        model.Port = 2;
        model.Raise(nameof(model.Label));
        model.Port = 3;
        model.Raise(null);
        model.Port = 4;
        model.Raise(string.Empty);

        // Assert
        Assert.Equal([1, 2, 3, 4], values);
    }

    [Fact]
    public void WhenPropertyChanged_ForwardedSelector_UsesOriginalCallerExpression()
    {
        // Arrange
        static ValidationSource<Endpoint> Watch(
            Endpoint model,
            Func<Endpoint, int> selector,
            [CallerArgumentExpression(nameof(selector))] string? expression = null
        ) => ValidationSource.CreateFor(model).WhenPropertyChanged(selector, expression);
        var model = new Endpoint();
        var source = Watch(model, endpoint => endpoint.Port);
        var values = new List<int>();
        using var subscription = source.ValidationRequested.Subscribe(_ => values.Add(model.Port));

        // Act
        model.Raise(nameof(model.Label));
        model.Port = 80;
        model.Raise(nameof(model.Port));

        // Assert
        Assert.Equal([80], values);
    }

    [Fact]
    public void WhenPropertyChanged_StaticSelector_ObservesNotificationsWithoutReadingProperty()
    {
        // Arrange
        var model = new Endpoint();
        var source = ValidationSource.CreateFor(model).WhenPropertyChanged(static x => x.Label);
        var calls = 0;

        // Act
        using var subscription = source.ValidationRequested.Subscribe(_ => calls++);
        model.Raise(nameof(model.Label));

        // Assert
        Assert.Equal(1, calls);
        Assert.Equal(0, model.LabelReads);
    }

    [Fact]
    public void WhenPropertyChanged_NestedSelector_FollowsReplacementAndNull()
    {
        // Arrange
        using var group = new ValidationGroup();
        var first = new Endpoint();
        var second = new Endpoint { Port = 80 };
        var model = new SettingsModel { Connection = first };
        var source = ValidationSource
            .CreateFor(model)
            .WhenPropertyChanged(x => x.Connection, c => c.Port);
        var values = new List<int?>();
        using var registration = group
            .RegisterFor(source)
            .AddRule(x =>
            {
                values.Add(x.Connection?.Port);
                return x.Connection?.Port > 0;
            });

        // Act
        first.Raise(nameof(first.Label));
        first.Raise(nameof(first.Port));
        model.Connection = second;
        var oldAttached = first.HasSubscribers;
        first.Raise(nameof(first.Port));
        model.Connection = null;
        var detached = !second.HasSubscribers;
        var validWithoutConnection = group.IsValid.CurrentValue;
        model.Connection = first;
        first.Port = 443;
        first.Raise(nameof(first.Port));
        registration.Dispose();

        // Assert
        Assert.Equal([0, 80, null, 0, 443], values);
        Assert.False(oldAttached);
        Assert.True(detached);
        Assert.False(validWithoutConnection);
        Assert.False(first.HasSubscribers);
        Assert.False(model.HasSubscribers);
    }

    [Fact]
    public void WhenPropertyChanged_SharedParent_ValidatesOncePerMatchingNotification()
    {
        // Arrange
        var model = new SettingsModel();
        var endpoint = new Endpoint();
        var source = ValidationSource
            .CreateFor(model)
            .WhenPropertyChanged(x => x.Connection)
            .WhenPropertyChanged(x => x.Connection, c => c.Port)
            .WhenPropertyChanged(x => x.Connection, c => c.Label)
            .WhenPropertyChanged(x => x.Connection, c => c.Port);
        var calls = 0;
        using var subscription = source.ValidationRequested.Subscribe(_ => calls++);

        // Act
        model.Connection = endpoint;
        endpoint.Raise(nameof(endpoint.Port));
        endpoint.Raise(nameof(endpoint.Label));
        endpoint.Raise(nameof(endpoint.Enabled));
        endpoint.Raise(null);
        model.Raise(string.Empty);

        // Assert
        Assert.Equal(5, calls);
        Assert.Equal(1, endpoint.SubscriberCount);
        Assert.Equal(0, endpoint.LabelReads);
    }

    [Fact]
    public void WhenPropertyChanged_ImmediateCorrectionAfterReplacement_ObservesNewChild()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new SettingsModel();
        var endpoint = new Endpoint();
        var source = ValidationSource
            .CreateFor(model)
            .WhenPropertyChanged(x => x.Connection, c => c.Port);
        using var registration = group.RegisterFor(source).AddRule(x => x.Connection?.Port > 0);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);
        using var correction = group
            .IsValid.Where(valid => !valid)
            .Subscribe(_ =>
            {
                endpoint.Port = 443;
                endpoint.Raise(nameof(endpoint.Port));
            });

        // Act
        model.Connection = endpoint;

        // Assert
        Assert.Equal([true, false, true], states);
    }

    [Fact]
    public void WhenPropertyChanged_CombinedWithStream_DetachesBothOnReplacement()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var limit = new ReactiveProperty<int>(10);
        var model = new Endpoint { Port = 15 };
        var source = ValidationSource
            .CreateFor(model)
            .WhenPropertyChanged(x => x.Port)
            .WhenChanged(limit);
        using var original = group.RegisterFor(source).AddRule(x => x.Port <= limit.Value);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        model.Raise(nameof(model.Port));
        limit.Value = 20;
        using var replacement = group.RegisterFor(ValidationSource.CreateFor(model));

        // Assert
        Assert.Equal([true, false, true], states);
        Assert.False(model.HasSubscribers);
        Assert.False(limit.HasObservers);
    }

    [Fact]
    public void WhenChanged_MultipleStreams_ChecksUntilAllComplete()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var port = new ReactiveProperty<int>(0);
        using var enabled = new ReactiveProperty<bool>(true);
        var settings = new Settings(port, enabled);
        var source = ValidationSource.CreateFor(settings).WhenChanged(port).WhenChanged(enabled);
        var initiallySubscribed = port.HasObservers || enabled.HasObservers;
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.RegisterFor(source).AddRule(x => x.IsValid).ForceValidate();
        port.Value = 80;
        port.Value = 0;
        port.OnCompleted();
        enabled.Value = false;
        enabled.Value = true;
        enabled.OnCompleted();

        // Assert
        Assert.False(initiallySubscribed);
        Assert.Equal([true, false, true, false, true, false, true], states);
        Assert.Throws<ObjectDisposedException>(registration.ForceValidate);
    }

    [Fact]
    public void WhenChanged_OneStreamFails_DetachesRemainingStreams()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var first = new Subject<Unit>();
        using var second = new ReactiveProperty<int>(0);
        var source = ValidationSource
            .CreateFor(new object())
            .WhenChanged(first)
            .WhenChanged(second);
        using var registration = group.RegisterFor(source).AddRule(_ => false).ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        first.OnCompleted(Result.Failure(new InvalidOperationException()));

        // Assert
        Assert.Equal([false, true], states);
        Assert.False(second.HasObservers);
        Assert.Throws<ObjectDisposedException>(registration.ForceValidate);
    }

    [Fact]
    public void WhenChanged_AfterRegistration_AffectsOnlyFutureRegistrations()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var signal = new ReactiveProperty<int>(0);
        var source = ValidationSource.CreateFor(new object());
        using var original = group.RegisterFor(source).AddRule(_ => false);

        // Act
        source.WhenChanged(signal);
        signal.Value = 1;
        var beforeReplacement = group.IsValid.CurrentValue;
        using var replacement = group.RegisterFor(source).AddRule(_ => false);
        signal.Value = 2;

        // Assert
        Assert.True(beforeReplacement);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_ReplacedDuringSubscription_IgnoresLateErrorFromOldSource()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        var changes = Observable.Create<Unit>(observer =>
        {
            group.RegisterFor(ValidationSource.CreateFor(model)).AddRule(_ => true).ForceValidate();
            observer.OnErrorResume(new InvalidOperationException());
            return Disposable.Empty;
        });

        // Act
        using var old = group.RegisterFor(ValidationSource.CreateFor(model).WhenChanged(changes));

        // Assert
        Assert.True(group.IsValid.CurrentValue);
        Assert.Throws<ObjectDisposedException>(old.ForceValidate);
    }

    [Fact]
    public void RegisterFor_ReplacementSubscriptionThrows_LeavesOldRulesDetached()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        using var original = group
            .RegisterFor(ValidationSource.CreateFor(model).WhenAnyPropertyChanged())
            .AddRule(x => x.Port > 0)
            .ForceValidate();
        using var trigger = new ReactiveProperty<int>();
        var replacement = ValidationSource.CreateFor(model).WhenChanged(trigger);
        trigger.Dispose();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        var error = Record.Exception(() => group.RegisterFor(replacement));

        // Assert
        Assert.IsType<ObjectDisposedException>(error);
        Assert.Throws<ObjectDisposedException>(original.ForceValidate);
        Assert.False(model.HasSubscribers);
        Assert.Equal([false, true], states);
    }

    [Fact]
    public void RegisterFor_LaterSubscriptionThrows_DetachesEarlierStreams()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var first = new ReactiveProperty<int>(1);
        using var second = new ReactiveProperty<int>(2);
        var source = ValidationSource
            .CreateFor(new object())
            .WhenChanged(first)
            .WhenChanged(second);
        second.Dispose();

        // Act
        var error = Record.Exception(() => group.RegisterFor(source));

        // Assert
        Assert.IsType<ObjectDisposedException>(error);
        Assert.False(first.HasObservers);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_SelfImplementedSource_SharesIdentityWithWrapper()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var port = new ReactiveProperty<int>(0);
        using var enabled = new ReactiveProperty<bool>(true);
        var settings = new Settings(port, enabled);
        using var original = group.RegisterFor(settings).AddRule(x => x.IsValid).ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        port.Value = 80;
        using var replacement = group
            .RegisterFor(ValidationSource.CreateFor(settings).WhenChanged(enabled))
            .AddRule(x => !x.IsValid);
        replacement.ForceValidate();
        port.Value = 0;
        var beforeSignal = group.IsValid.CurrentValue;
        enabled.Value = false;
        enabled.Value = true;

        // Assert
        Assert.False(port.HasObservers);
        Assert.False(beforeSignal);
        Assert.Equal([false, true, false, true], states);
        Assert.Throws<ObjectDisposedException>(original.ForceValidate);
    }

    [Fact]
    public void Dispose_ModelChangedByValiditySubscriber_DoesNotRunRemovedRule()
    {
        // Arrange
        using var group = new ValidationGroup();
        var model = new Endpoint();
        var values = new List<int>();
        using var registration = group
            .RegisterFor(ValidationSource.CreateFor(model).WhenAnyPropertyChanged())
            .AddRule(x =>
            {
                values.Add(x.Port);
                return x.Port > 0;
            })
            .ForceValidate();
        using var subscription = group
            .IsValid.Where(valid => valid)
            .Subscribe(_ =>
            {
                model.Port = 80;
                model.Raise(nameof(model.Port));
            });

        // Act
        registration.Dispose();

        // Assert
        Assert.Equal(80, model.Port);
        Assert.Equal([0], values);
        Assert.False(model.HasSubscribers);
        Assert.True(group.IsValid.CurrentValue);
    }

    private sealed class SettingsModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public bool HasSubscribers => PropertyChanged != null;
        public Endpoint? Connection
        {
            get;
            set
            {
                field = value;
                Raise(nameof(Connection));
            }
        }

        public void Raise(string? propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private sealed class Endpoint : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public int Port { get; set; }
        public bool Enabled { get; set; }
        public int LabelReads { get; private set; }
        public string Label
        {
            get
            {
                LabelReads++;
                return string.Empty;
            }
        }
        public bool HasSubscribers => PropertyChanged != null;
        public int SubscriberCount => PropertyChanged?.GetInvocationList().Length ?? 0;

        public void Raise(string? propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private sealed class Settings(ReactiveProperty<int> port, ReactiveProperty<bool> enabled)
        : IValidationSource<Settings>
    {
        public bool IsValid => !enabled.Value || port.Value > 0;
        public Settings Source => this;
        public Observable<Unit> ValidationRequested => port.AsUnitObservable();
    }
}
