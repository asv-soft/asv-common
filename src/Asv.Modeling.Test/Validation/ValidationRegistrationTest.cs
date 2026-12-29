using System.Runtime.CompilerServices;
using Asv.Common;
using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationRegistrationTest
{
    [Fact]
    public void RegisterFor_NoRules_ReplacesExistingValidatorWithoutRunningIt()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        var calls = 0;
        field.EnableValidation(_ =>
        {
            calls++;
            return new Exception("Required");
        });

        // Act
        using var registration = group.RegisterFor(field);
        field.Value = "changed";

        // Assert
        Assert.Equal(0, calls);
        Assert.False(field.HasErrors);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_EmptyReplacement_PreservesErrorsUntilNextValidation()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        using var original = group.RegisterFor(field).AddRule(Required).ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var replacement = group.RegisterFor(field);
        var errorsAfterReplacement = field.HasErrors;
        replacement.ForceValidate();

        // Assert
        Assert.True(errorsAfterReplacement);
        Assert.False(field.HasErrors);
        Assert.Equal([false, true], states);
    }

    [Fact]
    public void RegisterFor_SameProperty_ReplacesRulesWithoutTransientValidity()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        using var original = group.RegisterFor(field).AddRule(Required).ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var replacement = group.RegisterFor(field).AddRule(value => value.Length == 1);
        var staleRuleError = Record.Exception(() => original.AddRule(Required));
        var staleValidationError = Record.Exception(() => original.ForceValidate());
        original.Dispose();
        replacement.ForceValidate();
        field.Value = "x";
        field.Value = "xx";
        replacement.Dispose();

        // Assert
        Assert.Equal([false, true, false, true], states);
        Assert.True(field.HasErrors);
        Assert.IsType<ObjectDisposedException>(staleRuleError);
        Assert.IsType<ObjectDisposedException>(staleValidationError);
    }

    [Fact]
    public void RegisterFor_PreviousRuleFails_UsesOnlyNewRulesOnValueChange()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("initial");
        using var first = group.RegisterFor(field).AddRule(_ => false).ForceValidate();

        // Act
        using var second = group.RegisterFor(field).AddRule(Required);
        var validBeforeChange = group.IsValid.CurrentValue;
        field.Value = "new";

        // Assert
        Assert.False(validBeforeChange);
        Assert.False(field.HasErrors);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void RegisterFor_TwoGroups_ReplacesTrackingOnlyInCurrentGroup()
    {
        // Arrange
        using var first = new ValidationGroup();
        using var second = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        using var original = first.RegisterFor(field).AddRule(Required).ForceValidate();
        using var other = second.RegisterFor(field).AddRule(Required);

        // Act
        using var replacement = first.RegisterFor(field).AddRule(Required);
        replacement.Dispose();
        var secondStillInvalid = !second.IsValid.CurrentValue;
        field.Dispose();

        // Assert
        Assert.True(first.IsValid.CurrentValue);
        Assert.True(secondStillInvalid);
        Assert.True(second.IsValid.CurrentValue);
        Assert.Throws<ObjectDisposedException>(() => other.AddRule(Required));
    }

    [Fact]
    public void AddRule_MultipleRules_ValidatesInOrderUntilFirstFailure()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<int>(0);
        var calls = new List<string>();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group
            .RegisterFor(field)
            .AddRule(value =>
            {
                calls.Add("lower");
                return value > 0
                    ? ValidationResult.Success
                    : ValidationResult.FailFromErrorMessage("Too low", "Minimum is one");
            })
            .AddRule(value =>
            {
                calls.Add("upper");
                return value < 2
                    ? ValidationResult.Success
                    : new ValidationResult { IsSuccess = false };
            });
        var initialCalls = calls.Count;
        registration.ForceValidate();
        var firstErrors = field.GetErrors(nameof(field.Value)).Cast<object>().ToArray();
        field.Value = 2;
        var secondErrors = field.GetErrors(nameof(field.Value)).Cast<object>().ToArray();
        field.Value = 1;

        // Assert
        Assert.Equal(0, initialCalls);
        Assert.Equal(["lower", "lower", "upper", "lower", "upper"], calls);
        Assert.Equal("Minimum is one", Assert.Single(firstErrors).ToString());
        Assert.Equal(
            new UnknownValidationException().Message,
            Assert.Single(secondErrors).ToString()
        );
        Assert.Equal([true, false, true], states);
    }

    [Fact]
    public void AddRule_ThrowingBindableRule_ShowsGenericErrorUntilCorrection()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<int>(1);
        ReadOnlyReactiveProperty<int> source = field;
        using var registration = group.RegisterFor(source).AddRule(x => 10 / x > 0).ForceValidate();
        var states = new List<bool>();
        using var subscription = group.IsValid.Subscribe(states.Add);

        // Act
        field.Value = 0;
        var hasErrorsOnChange = field.HasErrors;
        var validOnChange = group.IsValid.CurrentValue;
        registration.ForceValidate();
        var errors = field.GetErrors(nameof(field.Value)).Cast<object>().ToArray();
        field.Value = 2;

        // Assert
        Assert.True(hasErrorsOnChange);
        Assert.False(validOnChange);
        Assert.Equal(
            new UnknownValidationException().LocalizedMessage,
            Assert.Single(errors).ToString()
        );
        Assert.Equal([true, false, true], states);
        Assert.False(field.HasErrors);
    }

    [Fact]
    public void AddRule_AfterValidation_AppliesOnNextCheck()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("a");
        using var registration = group.RegisterFor(field).AddRule(Required).ForceValidate();

        // Act
        registration.AddRule(value => value.Length >= 2);
        var validBeforeCheck = group.IsValid.CurrentValue;
        registration.ForceValidate();

        // Assert
        Assert.True(validBeforeCheck);
        Assert.False(group.IsValid.CurrentValue);
    }

    [Fact]
    public void ForceValidate_ThrowingRule_PreservesCauseAndSkipsRemainingRules()
    {
        // Arrange
        using var group = new ValidationGroup();
        var strategy = new RecordingStrategy();
        var cause = new InvalidOperationException("Internal failure details");
        var nextRuleCalled = false;
        using var registration = group
            .RegisterFor(new object(), strategy)
            .AddRule(_ => throw cause)
            .AddRule(_ =>
            {
                nextRuleCalled = true;
                return true;
            });

        // Act
        registration.ForceValidate();

        // Assert
        Assert.True(strategy.Result.IsFailed);
        var error = Assert.IsType<UnknownValidationException>(strategy.Result.ValidationException);
        Assert.Same(cause, error.InnerException);
        Assert.Equal(new UnknownValidationException().LocalizedMessage, error.LocalizedMessage);
        Assert.False(nextRuleCalled);
    }

    [Fact]
    public void Dispose_Registration_ReleasesRulesAndPreservesErrorsUntilNextCheck()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>(string.Empty);
        var calls = 0;
        using var registration = group
            .RegisterFor(field)
            .AddRule(value =>
            {
                calls++;
                return Required(value);
            })
            .ForceValidate();

        // Act
        registration.Dispose();
        var errorsAfterDisposal = field.HasErrors;
        field.ForceValidate();
        var errorsAfterCheck = field.HasErrors;
        field.Value = "changed";

        // Assert
        Assert.True(errorsAfterDisposal);
        Assert.False(errorsAfterCheck);
        Assert.Equal(1, calls);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispose_LongLivedProperty_ReleasesRuleTarget(bool completeProperty)
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("initial");
        var target = RegisterInstanceRule(group, field);

        // Act
        if (completeProperty)
        {
            field.OnCompleted();
        }
        else
        {
            group.Dispose();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var retained = target.IsAlive;
        GC.KeepAlive(field);

        // Assert
        Assert.False(retained);
    }

    [Fact]
    public void Dispose_DuringRule_SkipsRemainingRules()
    {
        // Arrange
        using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<int>();
        using var registration = group.RegisterFor(field);
        var nextRuleCalled = false;
        registration
            .AddRule(_ =>
            {
                registration.Dispose();
                return true;
            })
            .AddRule(_ =>
            {
                nextRuleCalled = true;
                return false;
            });

        // Act
        registration.ForceValidate();

        // Assert
        Assert.False(nextRuleCalled);
        Assert.False(field.HasErrors);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void Dispose_PreviousOwner_LeavesNewOwnersRulesActive()
    {
        // Arrange
        using var first = new ValidationGroup();
        using var second = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("initial");
        using var original = first.RegisterFor(field).AddRule(_ => true);
        using var replacement = second.RegisterFor(field).AddRule(Required);

        // Act
        original.Dispose();
        field.Value = string.Empty;

        // Assert
        Assert.True(first.IsValid.CurrentValue);
        Assert.False(second.IsValid.CurrentValue);
        Assert.True(field.HasErrors);
    }

    [Fact]
    public async Task DisposeAsync_Group_EndsRegistrationWithoutDisposingProperty()
    {
        // Arrange
        await using var group = new ValidationGroup();
        using var field = new BindableReactiveProperty<string>("valid");
        using var registration = group.RegisterFor(field).AddRule(Required);

        // Act
        await group.DisposeAsync();
        field.Value = string.Empty;

        // Assert
        Assert.False(field.HasErrors);
        Assert.Throws<ObjectDisposedException>(registration.ForceValidate);
        Assert.Throws<ObjectDisposedException>(() => group.RegisterFor(field));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterInstanceRule(
        ValidationGroup group,
        BindableReactiveProperty<string> field
    )
    {
        var allowed = new HashSet<string> { "initial" };
        group.RegisterFor(field).AddRule(allowed.Contains);
        return new WeakReference(allowed);
    }

    private static ValidationResult Required(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? ValidationResult.FailAsNullOrWhiteSpace
            : ValidationResult.Success;

    private sealed class RecordingStrategy : IValidationStrategy<int>
    {
        private Func<int, ValidationResult>? _validate;

        public ValidationResult Result { get; private set; }

        public Observable<bool> Observe(Func<int, ValidationResult> validate)
        {
            _validate = validate;
            return Observable.Never<bool>();
        }

        public void ForceValidate() =>
            Result = _validate?.Invoke(0) ?? throw new InvalidOperationException();
    }
}
