using R3;
using Xunit;

namespace Asv.Modeling.Test;

public sealed class ValidationControllerTest
{
    [Fact]
    public void RegisterFor_ChildRulesReplaced_PropagatesOnlyTheNewResult()
    {
        // Arrange
        using var parent = new Node();
        using var child = new Node();
        child.SetParent(parent);
        using var field = new BindableReactiveProperty<int>(0);
        using var original = child
            .Validation.RegisterFor(field)
            .AddRule(x => x > 0)
            .ForceValidate();
        var states = new List<bool>();
        using var subscription = parent.Validation.IsValid.Subscribe(states.Add);

        // Act
        using var replacement = child.Validation.RegisterFor(field).AddRule(x => x >= 0);
        var validBeforeValidation = parent.Validation.IsValid.CurrentValue;
        replacement.ForceValidate();
        field.Value = -1;
        child.SetParent(null);

        // Assert
        Assert.False(validBeforeValidation);
        Assert.False(child.Validation.IsValid.CurrentValue);
        Assert.Equal([false, true, false, true], states);
    }

    [Fact]
    public void AddRule_ControllerAsGroup_PropagatesCombinedValidityToParent()
    {
        // Arrange
        using var parent = new Node();
        using var branch = new Node();
        using var child = new Node();
        branch.SetParent(parent);
        child.SetParent(branch);
        ValidationGroup group = (ValidationController<Node>)branch.Validation;
        using var localRule = new ReactiveProperty<bool>(false);
        using var childRule = new ReactiveProperty<bool>(true);
        using var childRegistration = child.Validation.AddRule(childRule);
        var states = new List<bool>();
        using var subscription = parent.Validation.IsValid.Subscribe(states.Add);

        // Act
        using var registration = group.AddRule(localRule);
        childRule.Value = false;
        localRule.Value = true;
        var validWithChildError = group.IsValid.CurrentValue;
        childRule.Value = true;

        // Assert
        Assert.False(validWithChildError);
        Assert.True(group.IsValid.CurrentValue);
        Assert.Equal([true, false, true], states);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddRule_MultipleSources_RemovesOnlyCompletedOrDetachedSource(bool standaloneRoot)
    {
        // Arrange
        using var node = new Node();
        using IValidationGroup group = standaloneRoot ? new ValidationGroup() : node.Validation;
        using var first = new ReactiveProperty<bool>(false);
        using var second = new ReactiveProperty<bool>(false);

        // Act
        using var firstRegistration = group.AddRule(first);
        using var secondRegistration = group.AddRule(second);
        var initiallyValid = group.IsValid.CurrentValue;

        firstRegistration.Dispose();
        var validAfterFirstRemoval = group.IsValid.CurrentValue;
        second.Dispose();
        var validAfterSecondCompletion = group.IsValid.CurrentValue;
        first.Value = true;
        first.Value = false;

        // Assert
        Assert.False(initiallyValid);
        Assert.False(validAfterFirstRemoval);
        Assert.True(validAfterSecondCompletion);
        Assert.True(group.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_PreassignedParent_IgnoresRepeatedParentNotifications()
    {
        // Arrange
        var tracking = new TrackingController();
        using var parent = new Node(tracking);
        using var child = new Node();
        child.SetParent(parent);
        using var field = CreateInvalidField();

        // Act
        using var registration = child.Validation.AddRule(field.ObserveValidity());
        var validAfterRegistration = parent.Validation.IsValid.CurrentValue;
        child.SetParent(parent);
        child.SetParent(null);

        // Assert
        Assert.False(validAfterRegistration);
        Assert.Equal(1, tracking.RegistrationCount);
        Assert.True(parent.Validation.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_CorrectionDuringInitialNotification_UpdatesValidity()
    {
        // Arrange
        using var root = new Node();
        using var field = CreateInvalidField();
        using var subscription = root
            .Validation.IsValid.Where(valid => !valid)
            .Subscribe(_ => field.Value = "corrected");

        // Act
        using var registration = root.Validation.AddRule(field.ObserveValidity());

        // Assert
        Assert.False(field.HasErrors);
        Assert.True(root.Validation.IsValid.CurrentValue);
    }

    [Fact]
    public void ObserveValidity_InvalidField_TracksChangesUntilRemoval()
    {
        // Arrange
        using var root = new Node();
        using var field = CreateInvalidField();
        using var registration = root.Validation.AddRule(field.ObserveValidity());
        var states = new List<bool>();
        using var subscription = root.Validation.IsValid.Subscribe(states.Add);

        // Act
        field.Value = "valid";
        field.Value = string.Empty;
        registration.Dispose();
        field.Value = "valid";
        field.Value = string.Empty;

        // Assert
        Assert.Equal([false, true, false, true], states);
    }

    [Fact]
    public void SetParent_CorrectionDuringAttachment_UpdatesParentValidity()
    {
        // Arrange
        using var parent = new Node();
        using var child = new Node();
        using var field = new ReactiveProperty<bool>(false);
        using var registration = child.Validation.AddRule(field);
        using var correction = parent
            .Validation.IsValid.Where(valid => !valid)
            .Subscribe(_ => field.Value = true);
        var states = new List<bool>();
        using var subscription = parent.Validation.IsValid.Subscribe(states.Add);

        // Act
        child.SetParent(parent);

        // Assert
        Assert.True(child.Validation.IsValid.CurrentValue);
        Assert.Equal([true, false, true], states);
        Assert.True(parent.Validation.IsValid.CurrentValue);
    }

    [Fact]
    public void SetParent_BranchWithTwoErrors_TransfersErrorsBetweenIsolatedNodes()
    {
        // Arrange
        using var outer = new Node();
        using var first = new Node();
        using var second = new Node();
        first.Validation.StopPropagation();
        second.Validation.StopPropagation();
        using var group = new Node();
        using var child = new Node();
        using var name = CreateInvalidField();
        using var code = CreateInvalidField();
        first.SetParent(outer);
        child.SetParent(group);
        var controller = child.Validation;
        using var nameRegistration = controller.AddRule(name.ObserveValidity());
        using var codeRegistration = controller.AddRule(code.ObserveValidity());

        // Act
        group.SetParent(first);
        var firstAfterAttach = first.Validation.IsValid.CurrentValue;
        var outerAfterAttach = outer.Validation.IsValid.CurrentValue;
        group.SetParent(second);
        var firstAfterMove = first.Validation.IsValid.CurrentValue;
        var secondAfterMove = second.Validation.IsValid.CurrentValue;
        name.Value = "valid";
        var secondAfterOneCorrection = second.Validation.IsValid.CurrentValue;
        group.SetParent(null);
        var secondAfterDetach = second.Validation.IsValid.CurrentValue;
        group.SetParent(second);
        var secondAfterReattach = second.Validation.IsValid.CurrentValue;
        code.Value = "valid";

        // Assert
        Assert.False(firstAfterAttach);
        Assert.True(outerAfterAttach);
        Assert.True(firstAfterMove);
        Assert.False(secondAfterMove);
        Assert.False(secondAfterOneCorrection);
        Assert.True(secondAfterDetach);
        Assert.False(secondAfterReattach);
        Assert.True(second.Validation.IsValid.CurrentValue);
    }

    [Fact]
    public void ParentChanged_Completed_PropagatesUntilOwnerDisposal()
    {
        // Arrange
        using var parent = new Node();
        using var child = new Node();
        child.SetParent(parent);
        using var field = new ReactiveProperty<bool>(true);
        using var registration = child.Validation.AddRule(field);
        var states = new List<bool>();
        using var subscription = parent.Validation.IsValid.Subscribe(states.Add);

        // Act
        child.CompleteParentChanges();
        field.Value = false;
        var validAfterChange = child.Validation.IsValid.CurrentValue;
        child.Dispose();

        // Assert
        Assert.False(validAfterChange);
        Assert.Equal([true, false, true], states);
    }

    [Fact]
    public void StopPropagation_IndependentPortEditor_KeepsSettingsPageValid()
    {
        // Arrange
        using var page = new Node();
        using var port = new Node();
        using var endpoint = new Node();
        port.Validation.StopPropagation();
        port.SetParent(page);
        endpoint.SetParent(port);
        using var host = CreateInvalidField();
        var states = new List<bool>();
        using var subscription = page.Validation.IsValid.Subscribe(states.Add);

        // Act
        using var registration = endpoint.Validation.AddRule(host.ObserveValidity());
        var validWithMissingHost = port.Validation.IsValid.CurrentValue;
        host.Value = "localhost";

        // Assert
        Assert.False(validWithMissingHost);
        Assert.True(port.Validation.IsValid.CurrentValue);
        Assert.Equal([true], states);
    }

    [Fact]
    public void StopPropagation_ReentrantParentChange_RemainsDetached()
    {
        // Arrange
        using var first = new Node();
        using var second = new Node();
        using var child = new Node();
        using var field = CreateInvalidField();
        using var registration = child.Validation.AddRule(field.ObserveValidity());
        child.SetParent(first);
        var states = new List<bool>();
        using var subscription = second.Validation.IsValid.Subscribe(states.Add);
        using var stop = second
            .Validation.IsValid.Where(valid => !valid)
            .Subscribe(_ => child.Validation.StopPropagation());

        // Act
        child.SetParent(second);
        var firstAfterStop = first.Validation.IsValid.CurrentValue;
        child.SetParent(first);
        field.Value = "valid";
        field.Value = string.Empty;

        // Assert
        Assert.Equal([true, false, true], states);
        Assert.True(firstAfterStop);
        Assert.True(first.Validation.IsValid.CurrentValue);
        Assert.True(second.Validation.IsValid.CurrentValue);
        Assert.False(child.Validation.IsValid.CurrentValue);
    }

    [Fact]
    public void StopPropagation_AttachedInvalidNode_ReleasesParentAndKeepsLocalValidation()
    {
        // Arrange
        using var first = new Node();
        using var second = new Node();
        using var node = new Node();
        using var child = new Node();
        using var field = CreateInvalidField();
        node.SetParent(first);
        child.SetParent(node);
        using var registration = child.Validation.AddRule(field.ObserveValidity());
        var firstStates = new List<bool>();
        var secondStates = new List<bool>();
        var localStates = new List<bool>();
        using var firstSubscription = first.Validation.IsValid.Subscribe(firstStates.Add);
        using var secondSubscription = second.Validation.IsValid.Subscribe(secondStates.Add);
        using var localSubscription = node.Validation.IsValid.Subscribe(localStates.Add);

        // Act
        node.Validation.StopPropagation();
        var firstAfterStop = first.Validation.IsValid.CurrentValue;
        node.Validation.StopPropagation();
        node.SetParent(second);
        field.Value = "valid";
        field.Value = string.Empty;
        node.SetParent(first);

        // Assert
        Assert.True(firstAfterStop);
        Assert.Equal([false, true], firstStates);
        Assert.Equal([true], secondStates);
        Assert.Equal([false, true, false], localStates);
    }

    [Fact]
    public void Dispose_DynamicSection_RemovesOnlyItsOwnErrors()
    {
        // Arrange
        using var form = new Node();
        using var section = new Node();
        section.SetParent(form);
        using var name = CreateInvalidField();
        using var code = CreateInvalidField();
        using var sectionRule = section.Validation.AddRule(name.ObserveValidity());
        using var formRule = form.Validation.AddRule(code.ObserveValidity());
        var states = new List<bool>();
        using var subscription = form.Validation.IsValid.Subscribe(states.Add);

        // Act
        section.Dispose();
        var validAfterRemoval = form.Validation.IsValid.CurrentValue;
        code.Value = "fixed";
        name.Value = "updated";
        name.Value = string.Empty;

        // Assert
        Assert.False(validAfterRemoval);
        Assert.Equal([false, true], states);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_RegisteredInvalidField_RemovesErrorsAndStopsTracking(
        bool asyncDispose
    )
    {
        // Arrange
        using var root = new Node();
        var tracking = new TrackingController();
        using var nextParent = new Node(tracking);
        using var child = new Node();
        using var field = CreateInvalidField();
        child.SetParent(root);
        ValidationGroup group = (ValidationController<Node>)child.Validation;
        using var registration = group.AddRule(field.ObserveValidity());
        var validBeforeDisposal = root.Validation.IsValid.CurrentValue;

        // Act
        if (asyncDispose)
        {
            await group.DisposeAsync();
        }
        else
        {
            group.Dispose();
        }

        var validAfterDisposal = root.Validation.IsValid.CurrentValue;
        child.SetParent(nextParent);
        field.Value = "valid";
        field.Value = string.Empty;

        // Assert
        Assert.False(validBeforeDisposal);
        Assert.True(validAfterDisposal);
        Assert.True(root.Validation.IsValid.CurrentValue);
        Assert.Equal(0, tracking.RegistrationCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_RegistrationThrows_DetachesRemainingSourceAndParents(
        bool asyncDispose
    )
    {
        // Arrange
        using var root = new Node();
        using var child = new Node();
        var tracking = new TrackingController();
        using var nextParent = new Node(tracking);
        child.SetParent(root);
        var controller = (ValidationController<Node>)child.Validation;
        var failure = new InvalidOperationException("Unsubscribe failed");
        var throwing = Observable.Create<bool>(observer =>
        {
            observer.OnNext(false);
            return Disposable.Create(() => throw failure);
        });
        using var source = new ReactiveProperty<bool>(true);
        using var first = controller.AddRule(throwing);
        using var second = controller.AddRule(source);
        var states = new List<bool>();
        using var subscription = root.Validation.IsValid.Subscribe(states.Add);

        // Act
        var error = asyncDispose
            ? await Record.ExceptionAsync(() => controller.DisposeAsync().AsTask())
            : Record.Exception(controller.Dispose);
        child.SetParent(nextParent);

        // Assert
        Assert.False(source.HasObservers);
        Assert.Equal([false, true], states);
        Assert.Equal(0, tracking.RegistrationCount);
        var aggregate = Assert.IsType<AggregateException>(error);
        Assert.Same(failure, Assert.Single(aggregate.InnerExceptions));
    }

    private static BindableReactiveProperty<string> CreateInvalidField()
    {
        var field = new BindableReactiveProperty<string>(string.Empty);
        field.EnableValidation(value => string.IsNullOrEmpty(value) ? new Exception() : null);
        field.ForceValidate();
        return field;
    }

    private sealed class TrackingController : IValidationController
    {
        private readonly ValidationGroup _group = new();

        public int RegistrationCount { get; private set; }
        public ReadOnlyReactiveProperty<bool> IsValid => _group.IsValid;

        public IValidationRegistration<T> RegisterFor<T>(
            object key,
            IValidationStrategy<T> strategy
        ) => _group.RegisterFor(key, strategy);

        public IDisposable AddRule(Observable<bool> isValid)
        {
            RegistrationCount++;
            return _group.AddRule(isValid);
        }

        public void StopPropagation() { }

        public void Dispose() => _group.Dispose();
    }

    private sealed class Node(IValidationController? validation = null)
        : ISupportParentChange<Node>,
            ISupportValidation,
            IDisposable
    {
        private readonly Subject<Node?> _parentChanged = new();
        private IValidationController? _validation = validation;

        public IValidationController Validation =>
            _validation ??= new ValidationController<Node>(this);

        public Node? Parent { get; private set; }
        public Observable<Node?> ParentChanged => _parentChanged;

        public void SetParent(Node? parent)
        {
            Parent = parent;
            _parentChanged.OnNext(parent);
        }

        public void CompleteParentChanges() => _parentChanged.OnCompleted();

        public void Dispose()
        {
            _validation?.Dispose();
            _parentChanged.Dispose();
        }
    }
}
