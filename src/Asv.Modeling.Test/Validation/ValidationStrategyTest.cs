using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationStrategyTest
{
    [Fact]
    public void RegisterFor_ReadOnlyProperty_ValidatesOnlyChangesAndExplicitRequests()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var port = new ReactiveProperty<int>(0);
        ReadOnlyReactiveProperty<int> source = port;
        var calls = new List<int>();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group
            .RegisterFor(source)
            .AddRule(value =>
            {
                calls.Add(value);
                return value > 0;
            });
        var initialCalls = calls.Count;
        registration.ForceValidate();
        port.Value = 80;
        port.Value = -1;
        port.OnCompleted();

        // Assert
        Assert.Equal(0, initialCalls);
        Assert.Equal([0, 80, -1], calls);
        Assert.Equal([true, false, true, false, true], states);
        Assert.Throws<ObjectDisposedException>(registration.ForceValidate);
    }

    [Fact]
    public void RegisterFor_BindableAsReadOnlyProperty_UsesNativeValidation()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var name = new BindableReactiveProperty<string>(string.Empty);
        ReadOnlyReactiveProperty<string> source = name;

        // Act
        using var registration = group
            .RegisterFor(source)
            .AddRule(value => value.Length > 0)
            .ForceValidate();

        // Assert
        Assert.True(name.HasErrors);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_SameReactiveProperty_KeepsGroupsIndependent()
    {
        // Arrange
        using var first = new ValidationGroup();
        using var second = new ValidationGroup();
        using var input = new ReactiveProperty<int>(0);
        using var positive = first.RegisterFor(input).AddRule(x => x > 0).ForceValidate();
        using var negative = second.RegisterFor(input).AddRule(x => x < 0).ForceValidate();

        // Act
        input.Value = -1;
        var firstNegative = first.IsValid.CurrentValue;
        var secondNegative = second.IsValid.CurrentValue;
        input.Value = 1;

        // Assert
        Assert.False(firstNegative);
        Assert.True(secondNegative);
        Assert.True(first.IsValid.CurrentValue);
        Assert.False(second.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_ManualValidation_ReadsCurrentObjectOnDemand()
    {
        // Arrange
        using var group = new ValidationGroup();
        var interval = new Interval { Start = 5, End = 2 };
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group
            .RegisterFor(ValidationSource.CreateFor(interval))
            .AddRule(x => x.Start >= 0)
            .AddRule(x => x.Start < x.End)
            .ForceValidate();
        interval.End = 10;
        var validBeforeCheck = group.IsValid.CurrentValue;
        registration.ForceValidate();

        // Assert
        Assert.False(validBeforeCheck);
        Assert.Equal([true, false, true], states);
    }

    [Fact]
    public void RegisterFor_ReplacedRules_OnlyNewTriggerRemainsActive()
    {
        // Arrange
        using var group = new ValidationGroup();
        var interval = new Interval();
        using var oldTrigger = new Subject<Unit>();
        using var trigger = new Subject<Unit>();
        var detached = false;
        using var old = group
            .RegisterFor(
                ValidationSource
                    .CreateFor(interval)
                    .WhenChanged(oldTrigger.Do(onDispose: () => detached = true))
            )
            .AddRule(_ => false)
            .ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var current = group
            .RegisterFor(ValidationSource.CreateFor(interval).WhenChanged(trigger))
            .AddRule(x => x.End > x.Start);
        old.Dispose();
        interval.End = 1;
        oldTrigger.OnNext(Unit.Default);
        var validBeforeSignal = group.IsValid.CurrentValue;
        trigger.OnNext(Unit.Default);
        interval.End = -1;
        trigger.OnNext(Unit.Default);
        trigger.OnCompleted();

        // Assert
        Assert.True(detached);
        Assert.False(validBeforeSignal);
        Assert.Equal([false, true, false, true], states);
        Assert.Throws<ObjectDisposedException>(old.ForceValidate);
    }

    [Fact]
    public void RegisterFor_ReplayingTrigger_PreservesFailureUntilNextChange()
    {
        // Arrange
        using var group = new ValidationGroup();
        var interval = new Interval();
        using var old = group
            .RegisterFor(ValidationSource.CreateFor(interval))
            .AddRule(_ => false)
            .ForceValidate();
        using var trigger = new ReactiveProperty<int>(0);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var replacement = group
            .RegisterFor(ValidationSource.CreateFor(interval).WhenChanged(trigger))
            .AddRule(value => value.End > 0);
        trigger.Value = 1;
        interval.End = 1;
        trigger.Value = 2;

        // Assert
        Assert.Equal([false, true], states);
    }

    [Fact]
    public void RegisterFor_AddRuleHandle_KeepsIndependentRuleActive()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var source = new ReactiveProperty<bool>(false);
        using var handle = group.AddRule(source);

        // Act
        using var registration = group
            .RegisterFor(ValidationSource.CreateFor(handle))
            .ForceValidate();
        var beforeCorrection = group.IsValid.CurrentValue;
        source.Value = true;

        // Assert
        Assert.False(beforeCorrection);
        Assert.True(source.HasObservers);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_ReplacementDuringUnsubscribe_KeepsNewestRegistration()
    {
        // Arrange
        using var group = new ValidationGroup();
        var interval = new Interval();
        using var first = new Subject<Unit>();
        using var second = new ReactiveProperty<int>();
        using var third = new Subject<Unit>();
        void Replace() =>
            group
                .RegisterFor(ValidationSource.CreateFor(interval).WhenChanged(third))
                .AddRule(x => x.End > 0);
        using var old = group
            .RegisterFor(
                ValidationSource.CreateFor(interval).WhenChanged(first.Do(onDispose: Replace))
            )
            .AddRule(_ => false)
            .ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var replaced = group.RegisterFor(
            ValidationSource.CreateFor(interval).WhenChanged(second)
        );
        interval.End = 1;
        third.OnNext(Unit.Default);
        interval.End = 0;
        third.OnNext(Unit.Default);
        third.OnCompleted();

        // Assert
        Assert.False(second.HasObservers);
        Assert.Throws<ObjectDisposedException>(replaced.ForceValidate);
        Assert.Equal([false, true, false, true], states);
    }

    [Fact]
    public void RegisterFor_GroupDisposedDuringReplacement_DetachesNewTrigger()
    {
        // Arrange
        using var group = new ValidationGroup();
        var interval = new Interval();
        using var trigger = new Subject<Unit>();
        using var old = group.RegisterFor(
            ValidationSource.CreateFor(interval).WhenChanged(trigger.Do(onDispose: group.Dispose))
        );
        using var next = new ReactiveProperty<int>();

        // Act
        var error = Record.Exception(() =>
            group.RegisterFor(ValidationSource.CreateFor(interval).WhenChanged(next))
        );

        // Assert
        Assert.IsType<ObjectDisposedException>(error);
        Assert.False(next.HasObservers);
    }

    [Fact]
    public void RegisterFor_ValidationError_RecoversOnSuccessfulCheck()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var input = new ReactiveProperty<int>(1);
        using var rule = group.RegisterFor(input).AddRule(x => 10 / x > 0);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        input.Value = 0;
        input.Value = 1;
        input.OnErrorResume(new InvalidOperationException());
        rule.ForceValidate();

        // Assert
        Assert.Equal([true, false, true, false, true], states);
    }

    [Fact]
    public void Dispose_Group_DetachesReactiveAndObjectSources()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var input = new ReactiveProperty<int>(0);
        using var trigger = new Subject<Unit>();
        using var reactive = group.RegisterFor(input).AddRule(x => x > 0);
        var detached = false;
        using var manual = group
            .RegisterFor(
                ValidationSource
                    .CreateFor(new Interval())
                    .WhenChanged(trigger.Do(onDispose: () => detached = true))
            )
            .AddRule(_ => true);

        // Act
        group.Dispose();

        // Assert
        Assert.False(input.HasObservers);
        Assert.True(detached);
        Assert.Throws<ObjectDisposedException>(reactive.ForceValidate);
        Assert.Throws<ObjectDisposedException>(manual.ForceValidate);
    }

    [Fact]
    public void ObserveValidity_ExistingValidator_PreservesErrorsAndFollowsCompletion()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<bool>(false);
        field.EnableValidation(value => value ? new Exception("Unavailable") : null);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.AddRule(field.ObserveValidity());
        field.Value = true;
        field.OnCompleted();

        // Assert
        Assert.Equal([true, false, true], states);
    }

    private sealed class Interval
    {
        public int Start { get; set; }
        public int End { get; set; }
    }
}
