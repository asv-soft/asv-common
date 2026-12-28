using System.Collections;
using System.ComponentModel;
using Asv.Common;
using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationMixinTest
{
    [Fact]
    public void AddRule_MultipleRulesForOneSource_RemovesEachRuleIndependently()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var name = new ReactiveProperty<string>("a/b");
        using var length = group.AddRule(name, text => text.Length <= 2);
        using var characters = group.AddRule(name, text => !text.Contains('/'));
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        length.Dispose();
        var validWithSlash = group.IsValid.CurrentValue;
        name.Value = "long";
        name.Value = "/";
        characters.Dispose();

        // Assert
        Assert.False(validWithSlash);
        Assert.Equal([false, true, false, true], states);
    }

    [Fact]
    public void AddRule_NestedRulesForCustomObjects_CombinesAllResults()
    {
        // Arrange
        using var form = new ValidationGroup();
        using var section = new ValidationGroup();
        using var interval = new ReactiveProperty<Interval>(new Interval(5, 2));
        using var check = new ReactiveProperty<ValidationResult>(ValidationResult.Success);
        using var order = section.AddRule(interval, x => x.Start <= x.End);
        using var range = section.AddRule(
            interval,
            x => x.Start >= 0 ? ValidationResult.Success : ValidationResult.FailAsUnknown
        );
        using var result = form.AddRule(check);

        // Act
        using var nested = form.AddRule(section.IsValid);
        var validWithReversedInterval = form.IsValid.CurrentValue;
        interval.Value = new Interval(1, 2);
        var validWithCorrectInterval = form.IsValid.CurrentValue;
        check.Value = ValidationResult.FailAsUnknown;
        var validWithFailedCheck = form.IsValid.CurrentValue;
        interval.Value = new Interval(-1, 2);
        check.Value = ValidationResult.Success;
        var validWithNegativeStart = form.IsValid.CurrentValue;
        nested.Dispose();

        // Assert
        Assert.False(validWithReversedInterval);
        Assert.True(validWithCorrectInterval);
        Assert.False(validWithFailedCheck);
        Assert.False(validWithNegativeStart);
        Assert.True(form.IsValid.CurrentValue);
        Assert.False(section.IsValid.CurrentValue);
    }

    [Fact]
    public void AddRule_ThrowingRule_BlocksUntilNextSuccessfulResult()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var values = new Subject<int>();
        using var registration = group.AddRule(values, value => 10 / value > 0);

        // Act
        values.OnNext(1);
        var initiallyValid = group.IsValid.CurrentValue;
        values.OnNext(0);
        var validAfterException = group.IsValid.CurrentValue;
        values.OnNext(2);

        // Assert
        Assert.True(initiallyValid);
        Assert.False(validAfterException);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_BooleanProperty_TracksErrorsIndependentlyOfValue()
    {
        // Arrange
        using var field = new BindableReactiveProperty<bool>(false);
        field.EnableValidation(value => value ? new Exception("Unavailable") : null);
        using var errors = new ValidationGroup();
        using var condition = new ValidationGroup();

        // Act
        using var errorRegistration = errors.AddRule(field.ObserveValidity());
        using var valueRegistration = condition.AddRule(field);
        var initiallyValid = errors.IsValid.CurrentValue;
        var initiallyEnabled = condition.IsValid.CurrentValue;
        field.Value = true;

        // Assert
        Assert.True(initiallyValid);
        Assert.False(initiallyEnabled);
        Assert.True(field.HasErrors);
        Assert.False(errors.IsValid.CurrentValue);
        Assert.True(condition.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_RecoverableValueStreamError_UsesOnlyFieldErrors()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("host");
        using var registration = group.AddRule(field.ObserveValidity());
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        field.OnErrorResume(new InvalidOperationException());
        field.Value = "localhost";

        // Assert
        Assert.False(field.HasErrors);
        Assert.Equal([true], states);
    }

    [Fact]
    public void ObserveValidity_InitialSubscription_DoesNotInvokeValidator()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        var validationCalls = 0;
        field.EnableValidation(value =>
        {
            validationCalls++;
            return string.IsNullOrWhiteSpace(value) ? new Exception("Required") : null;
        });

        // Act
        using var registration = group.AddRule(field.ObserveValidity());
        var callsAfterRegistration = validationCalls;
        var hadErrorsAfterRegistration = field.HasErrors;
        var validAfterRegistration = group.IsValid.CurrentValue;
        field.ForceValidate();

        // Assert
        Assert.Equal(0, callsAfterRegistration);
        Assert.False(hadErrorsAfterRegistration);
        Assert.True(validAfterRegistration);
        Assert.Equal(1, validationCalls);
        Assert.True(field.HasErrors);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_ExistingValidator_PreservesInitialAndFutureErrors()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var name = new BindableReactiveProperty<string>(string.Empty);
        var required = new Exception("Required");
        name.EnableValidation(value => string.IsNullOrWhiteSpace(value) ? required : null);
        name.ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.AddRule(name.ObserveValidity());
        name.Value = "Serial";
        name.Value = " ";

        // Assert
        Assert.Equal([true, false, true, false], states);
        Assert.True(name.HasErrors);
    }

    [Fact]
    public void ObserveValidity_NotifyDataErrorInfo_TracksInitialAndChangedErrors()
    {
        // Arrange
        using var group = new ValidationGroup();
        var property = new ErrorSource();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.AddRule(property.ObserveValidity());
        property.SetErrors(false);
        property.SetErrors(true);

        // Assert
        Assert.Equal([true, false, true, false], states);
    }

    [Fact]
    public void ObserveValidity_StandaloneSubscription_TracksErrorsUntilDisposed()
    {
        // Arrange
        var property = new ErrorSource();
        var validity = property.ObserveValidity();
        var initiallySubscribed = property.HasSubscribers;
        var states = new List<bool>();

        // Act
        using var subscription = validity.Subscribe(states.Add);
        property.SetErrors(false);
        subscription.Dispose();
        property.SetErrors(true);

        // Assert
        Assert.False(initiallySubscribed);
        Assert.False(property.HasSubscribers);
        Assert.Equal([false, true], states);
    }

    [Fact]
    public void ObserveValidity_InitialReadThrows_DetachesEventHandler()
    {
        // Arrange
        using var group = new ValidationGroup();
        var source = new ErrorSource { ThrowOnRead = true };

        // Act
        var error = Record.Exception(() => group.AddRule(source.ObserveValidity()));

        // Assert
        Assert.IsType<InvalidOperationException>(error);
        Assert.False(source.HasSubscribers);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void Dispose_NotifyDataErrorInfoRegistration_DetachesEventHandler()
    {
        // Arrange
        using var group = new ValidationGroup();
        var property = new ErrorSource();
        using var registration = group.AddRule(property.ObserveValidity());
        var wasSubscribed = property.HasSubscribers;
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        registration.Dispose();
        property.SetErrors(false);
        property.SetErrors(true);

        // Assert
        Assert.True(wasSubscribed);
        Assert.False(property.HasSubscribers);
        Assert.Equal([false, true], states);
    }

    [Fact]
    public void Dispose_InvalidBindableProperty_RemovesItsRegistration()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("initial");
        field.EnableValidation(_ => new Exception("Invalid"));
        using var registration = group.AddRule(field.ObserveValidity());
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        field.Value = "changed";
        field.Dispose();

        // Assert
        Assert.Equal([true, false, true], states);
    }

    private sealed record Interval(int Start, int End);

    private sealed class ErrorSource : INotifyDataErrorInfo
    {
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

        public bool ThrowOnRead { get; init; }
        public bool HasErrors
        {
            get => ThrowOnRead ? throw new InvalidOperationException() : field;
            private set;
        } = true;
        public bool HasSubscribers => ErrorsChanged != null;

        public IEnumerable GetErrors(string? propertyName) =>
            HasErrors ? new[] { "Invalid" } : Array.Empty<string>();

        public void SetErrors(bool hasErrors)
        {
            HasErrors = hasErrors;
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(null));
        }
    }
}
