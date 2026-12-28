using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationGroupTest
{
    [Fact]
    public void AddRule_IndependentPortGroups_ControlsSaveCommandsSeparately()
    {
        // Arrange
        using var serial = new ValidationGroup();
        using var tcp = new ValidationGroup();
        using var baudRateValid = new ReactiveProperty<bool>(false);
        using var hostValid = new ReactiveProperty<bool>(true);
        using var serialRule = serial.AddRule(baudRateValid);
        using var tcpRule = tcp.AddRule(hostValid);
        using var saveSerial = serial.IsValid.ToReactiveCommand();
        using var saveTcp = tcp.IsValid.ToReactiveCommand();

        // Act
        var canSaveSerial = saveSerial.CanExecute();
        var canSaveTcp = saveTcp.CanExecute();
        hostValid.Value = false;
        baudRateValid.Value = true;

        // Assert
        Assert.False(canSaveSerial);
        Assert.True(canSaveTcp);
        Assert.True(saveSerial.CanExecute());
        Assert.False(saveTcp.CanExecute());
    }

    [Fact]
    public void AddRule_DependentFields_RevalidatesWhenEitherAngleChanges()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var start = new ReactiveProperty<int>(0);
        using var stop = new ReactiveProperty<int>(90);
        using var rule = group.AddRule(start.CombineLatest(stop, (a, b) => a != b));
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        start.Value = 90;
        stop.Value = 180;
        start.Value = 180;

        // Assert
        Assert.Equal([true, false, true, false], states);
    }

    [Fact]
    public void AddRule_OptionalEndpoint_IgnoresMissingHostWhileDisabled()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var enabled = new ReactiveProperty<bool>(false);
        using var host = new ReactiveProperty<string>(string.Empty);
        using var rule = group.AddRule(
            enabled.CombineLatest(
                host,
                (active, text) => !active || !string.IsNullOrWhiteSpace(text)
            )
        );
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        enabled.Value = true;
        host.Value = "localhost";
        host.Value = string.Empty;
        enabled.Value = false;

        // Assert
        Assert.Equal([true, false, true, false, true], states);
    }

    [Fact]
    public void AddRule_CorrectionDuringRegistration_PublishesCorrectedValidity()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new ReactiveProperty<bool>(false);
        using var correction = group
            .IsValid.Where(valid => !valid)
            .Subscribe(_ => field.Value = true);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.AddRule(field);

        // Assert
        Assert.Equal([true, false, true], states);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_ReentrantChangeFromAnotherSource_PublishesLatestValidityInOrder()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var first = new ReactiveProperty<bool>(false);
        using var second = new ReactiveProperty<bool>(true);
        using var firstRegistration = group.AddRule(first);
        using var secondRegistration = group.AddRule(second);
        using var change = group.IsValid.Where(valid => valid).Subscribe(_ => second.Value = false);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        first.Value = true;

        // Assert
        Assert.Equal([false, true, false], states);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_SameSourceTwice_RemovesRegistrationsIndependently()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var source = new ReactiveProperty<bool>(false);
        using var first = group.AddRule(source);
        using var second = group.AddRule(source);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        first.Dispose();
        var validAfterFirstRemoval = group.IsValid.CurrentValue;
        source.Value = true;
        source.Value = false;
        second.Dispose();
        source.Value = true;
        source.Value = false;

        // Assert
        Assert.False(validAfterFirstRemoval);
        Assert.Equal([false, true, false, true], states);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddRule_ReentrantChange_PropagatesLatestValidityToParent(bool initial)
    {
        // Arrange
        using var parent = new ValidationGroup();
        using var child = new ValidationGroup();
        using var field = new ReactiveProperty<bool>(initial);
        using var registration = child.AddRule(field);
        using var correction = child
            .IsValid.Where(valid => valid != initial)
            .Subscribe(_ => field.Value = initial);
        using var nested = parent.AddRule(child.IsValid);
        var states = new List<bool>();
        using var subscription = parent.IsValid.Subscribe(states.Add);

        // Act
        field.Value = !initial;

        // Assert
        Assert.Equal(initial, child.IsValid.CurrentValue);
        Assert.Equal(initial, parent.IsValid.CurrentValue);
        Assert.Equal([initial, !initial, initial], states);
    }

    [Fact]
    public void AddRule_ReentrantRemoval_NotifiesSubscribersInTheSameOrder()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new ReactiveProperty<bool>(true);
        using var registration = group.AddRule(field);
        var before = new List<bool>();
        var after = new List<bool>();
        using var first = group.IsValid.Subscribe(before.Add);
        using var removal = group
            .IsValid.Where(valid => !valid)
            .Subscribe(_ => registration.Dispose());
        using var last = group.IsValid.Subscribe(after.Add);

        // Act
        field.Value = false;

        // Assert
        Assert.Equal([true, false, true], before);
        Assert.Equal(before, after);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_SuccessiveReentrantChanges_PublishesUntilStable()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new ReactiveProperty<bool>(true);
        using var registration = group.AddRule(field);
        using var changes = group.IsValid.Skip(1).Take(2).Subscribe(valid => field.Value = !valid);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        field.Value = false;

        // Assert
        Assert.Equal([true, false, true, false], states);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_ThrowingSubscription_RollsBackRegistration()
    {
        // Arrange
        using var group = new ValidationGroup();
        var source = Observable.Create<bool>(observer =>
        {
            observer.OnNext(false);
            throw new InvalidOperationException();
        });

        // Act
        var error = Record.Exception(() => group.AddRule(source));

        // Assert
        Assert.IsType<InvalidOperationException>(error);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_PendingSources_BlocksUntilEachReportsOrCompletes()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var first = new Subject<bool>();
        using var second = new Subject<bool>();
        var initiallyValid = group.IsValid.CurrentValue;

        // Act
        using var firstRegistration = group.AddRule(first);
        var validWhileWaiting = group.IsValid.CurrentValue;
        using var secondRegistration = group.AddRule(second);
        first.OnNext(true);
        var validWithOnePending = group.IsValid.CurrentValue;
        second.OnCompleted();
        var validAfterSecondCompletes = group.IsValid.CurrentValue;
        first.OnNext(false);
        var validWithFirstError = group.IsValid.CurrentValue;
        first.OnCompleted();

        // Assert
        Assert.True(initiallyValid);
        Assert.False(validWhileWaiting);
        Assert.False(validWithOnePending);
        Assert.True(validAfterSecondCompletes);
        Assert.False(validWithFirstError);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_SynchronousSources_SkipsIntermediatePendingState()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var ready = new ReactiveProperty<bool>(true);
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var first = group.AddRule(ready);
        using var second = group.AddRule(Observable.Empty<bool>());

        // Assert
        Assert.Equal([true], states);
    }

    [Fact]
    public void AddRule_RecoverableError_BlocksUntilNextValidResult()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var source = new Subject<bool>();
        using var registration = group.AddRule(source);

        // Act
        source.OnNext(true);
        source.OnErrorResume(new InvalidOperationException());
        var validAfterError = group.IsValid.CurrentValue;
        source.OnNext(true);

        // Assert
        Assert.False(validAfterError);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_SynchronousFailure_SkipsPendingState()
    {
        // Arrange
        using var group = new ValidationGroup();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);
        var source = Observable.Create<bool>(observer =>
        {
            observer.OnCompleted(Result.Failure(new InvalidOperationException()));
            return Disposable.Empty;
        });

        // Act
        using var registration = group.AddRule(source);

        // Assert
        Assert.Equal([true], states);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddRule_CompletedInvalidSource_RemovesOnlyItsOwnError(bool success)
    {
        // Arrange
        using var group = new ValidationGroup();
        using var sibling = new ReactiveProperty<bool>(false);
        using var other = group.AddRule(sibling);
        using var source = new Subject<bool>();
        using var registration = group.AddRule(source);
        source.OnNext(false);
        var result = success ? Result.Success : Result.Failure(new InvalidOperationException());
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        source.OnCompleted(result);
        var validWithSiblingError = group.IsValid.CurrentValue;
        sibling.Value = true;
        var validBeforeDisposal = group.IsValid.CurrentValue;
        sibling.Value = false;
        registration.Dispose();
        registration.Dispose();

        // Assert
        Assert.False(validWithSiblingError);
        Assert.True(validBeforeDisposal);
        Assert.Equal([false, true, false], states);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddRule_DisposedGroup_ThrowsObjectDisposedException(bool asyncDispose)
    {
        // Arrange
        await using var group = new ValidationGroup();
        using var source = new Subject<bool>();
        if (asyncDispose)
        {
            await group.DisposeAsync();
        }
        else
        {
            group.Dispose();
        }

        // Act
        var error = Record.Exception(() => group.AddRule(source));

        // Assert
        Assert.IsType<ObjectDisposedException>(error);
    }

    [Fact]
    public void Dispose_NestedGroup_RemovesItsErrorsFromParent()
    {
        // Arrange
        using var parent = new ValidationGroup();
        using var child = new ValidationGroup();
        using var source = new ReactiveProperty<bool>(false);
        using var field = child.AddRule(source);
        using var nested = parent.AddRule(child.IsValid);
        var states = new List<bool>();
        using var subscription = parent.IsValid.Subscribe(states.Add);

        // Act
        child.Dispose();
        source.Value = true;
        source.Value = false;

        // Assert
        Assert.Equal([false, true], states);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_PartiallyDetachedGroup_UnsubscribesEachSourceOnce(bool asyncDispose)
    {
        // Arrange
        await using var group = new ValidationGroup();
        using var pending = new Subject<bool>();
        using var invalid = new ReactiveProperty<bool>(false);
        var pendingDisposals = 0;
        var removedDisposals = 0;
        var invalidDisposals = 0;
        using var first = group.AddRule(pending.Do(onDispose: () => pendingDisposals++));
        using var removed = group.AddRule(invalid.Do(onDispose: () => removedDisposals++));
        using var last = group.AddRule(invalid.Do(onDispose: () => invalidDisposals++));
        removed.Dispose();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        if (asyncDispose)
        {
            await group.DisposeAsync();
        }
        else
        {
            group.Dispose();
        }

        // Assert
        Assert.Equal(1, pendingDisposals);
        Assert.Equal(1, removedDisposals);
        Assert.Equal(1, invalidDisposals);
        Assert.Equal([false], states);
    }

    [Fact]
    public void Dispose_MultipleRegistrationsThrow_ReportsAllFailuresAfterCompletion()
    {
        // Arrange
        using var group = new ValidationGroup();
        var first = new InvalidOperationException("First failure");
        var second = new InvalidOperationException("Second failure");
        group.AddRule(Observable.Create<bool>(_ => Disposable.Create(() => throw first)));
        group.AddRule(Observable.Create<bool>(_ => Disposable.Create(() => throw second)));
        var completions = 0;
        using var subscription = group.IsValid.Subscribe(_ => { }, _ => completions++);

        // Act
        var error = Record.Exception(group.Dispose);
        group.Dispose();

        // Assert
        Assert.Equal(1, completions);
        var aggregate = Assert.IsType<AggregateException>(error);
        Assert.Equal(2, aggregate.InnerExceptions.Count);
        Assert.Contains(first, aggregate.InnerExceptions);
        Assert.Contains(second, aggregate.InnerExceptions);
    }

    [Fact]
    public void Dispose_SourceChangedByValiditySubscriber_DoesNotRunRemovedPredicate()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var input = new ReactiveProperty<int>(0);
        var values = new List<int>();
        using var registration = group.AddRule(
            input,
            value =>
            {
                values.Add(value);
                return value > 0;
            }
        );
        using var subscription = group
            .IsValid.Where(valid => valid)
            .Subscribe(_ => input.Value = 1);

        // Act
        registration.Dispose();

        // Assert
        Assert.Equal(1, input.Value);
        Assert.Equal([0], values);
        Assert.False(input.HasObservers);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void Dispose_ActiveRegistration_UnsubscribesWithoutDisposingSource()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var source = new Subject<bool>();
        var count = 0;
        using var registration = group.AddRule(source.Do(_ => count++));
        source.OnNext(true);

        // Act
        group.Dispose();
        source.OnNext(false);

        // Assert
        Assert.Equal(1, count);
    }
}
