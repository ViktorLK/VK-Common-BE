using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace VK.Blocks.Core.UnitTests.DependencyInjection;

public sealed class VKBlockRegistrationExtensionsTests
{
    private readonly ServiceCollection _services = new ServiceCollection();

    [Fact]
    public void AddVKBlockOptions_FromConfiguration_ShouldBindAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Test:Value"] = "Hello"
            })
            .Build();

        // Act
        var options = _services.AddVKBlockOptions<TestOptions>(config);

        // Assert
        options.Value.Should().Be("Hello");

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredService<IOptions<TestOptions>>().Value.Value.Should().Be("Hello");
        provider.GetRequiredService<TestOptions>().Value.Should().Be("Hello");
    }

    [Fact]
    public void AddVKBlockOptions_FromFunc_ShouldConfigureAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        var options = _services.AddVKBlockOptions<TestOptions>(config, o => o with { Value = "Manual" });

        // Assert
        options.Value.Should().Be("Manual");

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredService<IOptions<TestOptions>>().Value.Value.Should().Be("Manual");
        provider.GetRequiredService<TestOptions>().Value.Should().Be("Manual");
    }

    [Fact]
    public void AddVKBlockOptions_FromAction_BridgeShouldConfigureAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MutableTest:Value"] = "FromConfig"
            })
            .Build();

        // Act - Using standard Action<TOptions> bridge
        Action<MutableTestOptions> configure = opt => opt.Value = "BridgedActionValue";
        var options = _services.AddVKBlockOptions<MutableTestOptions>(config, configure);

        // Assert
        options.Value.Should().Be("BridgedActionValue");

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredService<IOptions<MutableTestOptions>>().Value.Value.Should().Be("BridgedActionValue");
        provider.GetRequiredService<MutableTestOptions>().Value.Should().Be("BridgedActionValue");
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_FromAction_BridgeShouldConfigureAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act - Using standard Keyed Action<TOptions> bridge
        Action<MutableTestOptions> configure = opt => opt.Value = "KeyedActionValue";
        var options = _services.AddVKBlockOptions<MutableTestOptions>(config, "CustomKey", configure);

        // Assert
        options.Value.Should().Be("KeyedActionValue");

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredKeyedService<MutableTestOptions>("CustomKey").Value.Should().Be("KeyedActionValue");
        provider.GetRequiredService<IOptionsMonitor<MutableTestOptions>>().Get("CustomKey").Value.Should().Be("KeyedActionValue");
    }

    [Fact]
    public void AddVKBlockOptions_IsIdempotent()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        _services.AddVKBlockOptions<TestOptions>(config);
        var countBefore = _services.Count;
        _services.AddVKBlockOptions<TestOptions>(config);

        // Assert
        _services.Count.Should().Be(countBefore);
    }

    [Fact]
    public void WithScoped_ShouldReplaceRegistration()
    {
        // Arrange
        _services.AddScoped<ITestService, DefaultService>();
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.WithScoped<TestMarker, ITestService, CustomService>();

        // Assert
        var descriptor = _services.Single(d => d.ServiceType == typeof(ITestService));
        descriptor.ImplementationType.Should().Be(typeof(CustomService));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void WithSingleton_ShouldReplaceRegistration()
    {
        // Arrange
        _services.AddSingleton<ITestService, DefaultService>();
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.WithSingleton<TestMarker, ITestService, CustomService>();

        // Assert
        var descriptor = _services.Single(d => d.ServiceType == typeof(ITestService));
        descriptor.ImplementationType.Should().Be(typeof(CustomService));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Fact]
    public void WithTransient_ShouldReplaceRegistration()
    {
        // Arrange
        _services.AddTransient<ITestService, DefaultService>();
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.WithTransient<TestMarker, ITestService, CustomService>();

        // Assert
        var descriptor = _services.Single(d => d.ServiceType == typeof(ITestService));
        descriptor.ImplementationType.Should().Be(typeof(CustomService));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Transient);
    }

    [Fact]
    public void TryAddEnumerableScoped_ShouldAddOnlyOnce()
    {
        // Act
        _services.TryAddEnumerableScoped<ITestService, CustomService>();
        _services.TryAddEnumerableScoped<ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
    }

    [Fact]
    public void Builder_TryAddEnumerableScoped_ShouldAddOnlyOnce()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.TryAddEnumerableScoped<TestMarker, ITestService, CustomService>();
        builder.TryAddEnumerableScoped<TestMarker, ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
    }

    [Fact]
    public void TryAddEnumerableSingleton_ShouldAddOnlyOnce()
    {
        // Act
        _services.TryAddEnumerableSingleton<ITestService, CustomService>();
        _services.TryAddEnumerableSingleton<ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
        _services.First(d => d.ServiceType == typeof(ITestService)).Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Fact]
    public void TryAddEnumerableTransient_ShouldAddOnlyOnce()
    {
        // Act
        _services.TryAddEnumerableTransient<ITestService, CustomService>();
        _services.TryAddEnumerableTransient<ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
        _services.First(d => d.ServiceType == typeof(ITestService)).Lifetime.Should().Be(ServiceLifetime.Transient);
    }

    [Fact]
    public void Builder_TryAddEnumerableSingleton_ShouldAddOnlyOnce()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.TryAddEnumerableSingleton<TestMarker, ITestService, CustomService>();
        builder.TryAddEnumerableSingleton<TestMarker, ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
    }

    [Fact]
    public void Builder_TryAddEnumerableTransient_ShouldAddOnlyOnce()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();
        var builder = new VKBlockBuilder<TestMarker>(_services, config);

        // Act
        builder.TryAddEnumerableTransient<TestMarker, ITestService, CustomService>();
        builder.TryAddEnumerableTransient<TestMarker, ITestService, CustomService>();

        // Assert
        _services.Where(d => d.ServiceType == typeof(ITestService)).Should().HaveCount(1);
    }

    private sealed record TestOptions : IVKBlockOptions
    {
        public static string SectionName => "Test";
        public string Value { get; init; } = "";
    }

    private sealed class MutableTestOptions : IVKBlockOptions
    {
        public static string SectionName => "MutableTest";
        public string Value { get; set; } = "";
    }

    private interface ITestService;
    private sealed class DefaultService : ITestService;
    private sealed class CustomService : ITestService;
    private sealed class TestMarker : IVKBlockMarker, IVKBlockMarkerProvider<TestMarker>
    {
        public static IVKBlockMarker Instance { get; } = new TestMarker();
        public string Name => "Test";
        public string Identifier => "Test";
        public string Version => "1.0.0";
        public IReadOnlyList<IVKBlockMarker> Dependencies => [];
        public string ActivitySourceName => "Test";
        public string MeterName => "Test";
    }

    [Fact]
    public void EnsureCoreBlockRegistered_WhenMissing_ShouldThrow()
    {
        // Act
        Action act = () => _services.EnsureCoreBlockRegistered<TestMarker>();

        // Assert
        act.Should().Throw<VKDependencyException>()
            .WithMessage("*requires 'VK.Blocks.Core' to be registered first*");
    }

    [Fact]
    public void EnsureCoreBlockRegistered_WhenPresent_ShouldNotThrow()
    {
        // Arrange
        _services.AddVKCoreBlock(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());

        // Act
        Action act = () => _services.EnsureCoreBlockRegistered<TestMarker>();

        // Assert
        act.Should().NotThrow();
    }

    // ==========================================
    // OPTIONS REGISTRATION TESTS (A-F Scenarios)
    // ==========================================

    #region A. Configuration Binding

    // A-01: Section exists, binds successfully
    [Fact]
    public void AddVKBlockOptions_WhenSectionExists_BindsOptionsAndRegistersSingletons()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists",
                ["Validated:NumberValue"] = "42"
            })
            .Build();

        // Act
        var result = _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        result.RequiredValue.Should().Be("Exists");
        result.NumberValue.Should().Be(42);

        provider.GetRequiredService<ValidatedOptions>().Should().BeSameAs(result);
        provider.GetRequiredService<IOptions<ValidatedOptions>>().Value.Should().BeSameAs(result);
    }

    // A-02: Section does not exist at all
    // If there is validation for required fields, an exception is thrown on first access
    [Fact]
    public void AddVKBlockOptions_WhenSectionDoesNotExistAndHasRequiredFields_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>()) // Empty config
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>()
            .And.Message.Should().Contain("RequiredValue");
    }

    // A-03: Section exists but all values are null
    [Fact]
    public void AddVKBlockOptions_WhenSectionIsEmptyAndHasRequiredFields_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = null,
                ["Validated:NumberValue"] = null
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>();
    }

    // A-04: Some fields are missing in the section (required properties are not set)
    [Fact]
    public void AddVKBlockOptions_WhenRequiredFieldsMissing_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:NumberValue"] = "10" // RequiredValue is missing
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>()
            .And.Message.Should().Contain("RequiredValue");
    }

    #endregion

    #region B. Transform Chain

    // B-01: transform is null, no transformation is performed
    [Fact]
    public void AddVKBlockOptions_WhenTransformIsNull_KeepsOriginalConfigValues()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original",
                ["Validated:NumberValue"] = "42"
            })
            .Build();

        // Act
        var result = _services.AddVKBlockOptions<ValidatedOptions>(config, transform: null);

        // Assert
        result.RequiredValue.Should().Be("Original");
    }

    // B-02: transform modifies a single field
    [Fact]
    public void AddVKBlockOptions_WhenTransformModifiesField_ReturnsTransformedInstance()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original",
                ["Validated:NumberValue"] = "42"
            })
            .Build();

        // Act
        var result = _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "Overridden" });
        using var provider = _services.BuildServiceProvider();

        // Assert
        result.RequiredValue.Should().Be("Overridden");
        provider.GetRequiredService<ValidatedOptions>().RequiredValue.Should().Be("Overridden");
        provider.GetRequiredService<IOptions<ValidatedOptions>>().Value.RequiredValue.Should().Be("Overridden");
    }

    // B-03: transform returns the same instance (identity transform)
    [Fact]
    public void AddVKBlockOptions_WhenTransformReturnsSameInstance_SucceedsNormally()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original"
            })
            .Build();

        // Act
        var result = _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt);

        // Assert
        result.RequiredValue.Should().Be("Original");
    }

    // B-04: transform changes a required field to an empty string
    [Fact]
    public void AddVKBlockOptions_WhenTransformCreatesInvalidState_ValidationCatchesItAndThrows()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "ValidOriginal"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "" });
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>();
    }

    // B-05: transform throws an exception
    [Fact]
    public void AddVKBlockOptions_WhenTransformThrowsException_PropagatesException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original"
            })
            .Build();

        // Act
        Action act = () => _services.AddVKBlockOptions<ValidatedOptions>(config, opt => throw new InvalidOperationException("boom"));

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("boom");
    }

    #endregion

    #region C. Validation Rules

    // C-01: DataAnnotations validation fails
    [Fact]
    public void AddVKBlockOptions_WhenDataAnnotationsViolated_ThrowsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "" // violates [Required]
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>();
    }

    // C-02: Custom IValidateOptions validation fails
    [Fact]
    public void AddVKBlockOptions_WhenCustomValidatorFails_ThrowsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "-5" // custom validator should fail
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();

        using var provider = _services.BuildServiceProvider();

        // Act & Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>().And.Message.Should().Contain("NumberValue must be positive.");
    }

    // C-03: Multiple validators, all fail
    [Fact]
    public void AddVKBlockOptions_WhenMultipleValidatorsFail_DoesNotShortCircuitAndCollectsAllFailures()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "-10"
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockFailureValidator("Mock error 1"));
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockFailureValidator("Mock error 2"));

        using var provider = _services.BuildServiceProvider();

        // Act
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;

        // Assert
        var ex = act.Should().Throw<OptionsValidationException>().Which;
        ex.Failures.Should().HaveCount(3);
        ex.Failures.Should().Contain("NumberValue must be positive.");
        ex.Failures.Should().Contain("Mock error 1");
        ex.Failures.Should().Contain("Mock error 2");
    }

    // C-04: Multiple validators, some fail
    [Fact]
    public void AddVKBlockOptions_WhenSomeValidatorsFail_CollectsOnlyFailingErrors()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "10" // CustomValidatedOptionsValidator succeeds
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockFailureValidator("Mock error 1"));
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockSuccessValidator());
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockFailureValidator("Mock error 3"));

        using var provider = _services.BuildServiceProvider();

        // Act
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;

        // Assert
        var ex = act.Should().Throw<OptionsValidationException>().Which;
        ex.Failures.Should().HaveCount(2);
        ex.Failures.Should().Contain("Mock error 1");
        ex.Failures.Should().Contain("Mock error 3");
    }

    // C-05: All validators pass
    [Fact]
    public void AddVKBlockOptions_WhenAllValidatorsSucceed_ResolvesSuccessfully()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "5"
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();
        _services.AddSingleton<IValidateOptions<ValidatedOptions>>(new MockSuccessValidator());

        using var provider = _services.BuildServiceProvider();

        // Act & Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().NotThrow();
    }

    // C-06: Direct TOptions injection with invalid configuration should trigger BlockOptionsFactory validation
    [Fact]
    public void AddVKBlockOptions_WhenDirectInjectionAndValidationFails_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "", // violates [Required]
                ["Validated:NumberValue"] = "-5" // violates CustomValidatedOptionsValidator
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();

        using var provider = _services.BuildServiceProvider();

        // Act
        var act = () => _ = provider.GetRequiredService<ValidatedOptions>();

        // Assert
        var ex = act.Should().Throw<OptionsValidationException>().Which;
        ex.Failures.Should().Contain(f => f.Contains("RequiredValue"));
        ex.Failures.Should().Contain("NumberValue must be positive.");
    }

    // C-07: Direct TOptions injection when transform creates invalid state should trigger validation
    [Fact]
    public void AddVKBlockOptions_WhenDirectInjectionAndTransformCreatesInvalidState_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "ValidOriginal",
                ["Validated:NumberValue"] = "10"
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "" });
        using var provider = _services.BuildServiceProvider();

        // Act & Assert
        var act = () => _ = provider.GetRequiredService<ValidatedOptions>();
        act.Should().Throw<OptionsValidationException>()
            .And.Message.Should().Contain("RequiredValue");
    }

    // C-08: Cumulative transform fixes initially invalid configuration; direct injection succeeds and matches IOptions<T>
    [Fact]
    public void AddVKBlockOptions_WhenCumulativeTransformFixesInvalidConfig_DirectInjectionSucceeds()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "",
                ["Validated:NumberValue"] = "-1"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();
        var fixedOptions = _services.AddVKBlockOptions<ValidatedOptions>(
            config,
            opt => opt with { RequiredValue = "Fixed", NumberValue = 5 });

        using var provider = _services.BuildServiceProvider();

        // Assert
        var direct = provider.GetRequiredService<ValidatedOptions>();
        var viaOptions = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        direct.Should().BeSameAs(fixedOptions);
        viaOptions.Should().BeSameAs(fixedOptions);
        direct.RequiredValue.Should().Be("Fixed");
        direct.NumberValue.Should().Be(5);
    }

    #endregion

    #region D. Multiple registrations of the same type and idempotency

    // D-01: Same TOptions registered twice without transform
    [Fact]
    public void AddVKBlockOptions_WhenCalledTwiceWithoutTransform_ReturnsSameInstanceAndSingleRegistration()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original"
            })
            .Build();

        // Act
        var first = _services.AddVKBlockOptions<ValidatedOptions>(config);
        var second = _services.AddVKBlockOptions<ValidatedOptions>(config);

        // Assert
        first.Should().BeSameAs(second);
        _services.Count(d => d.ServiceType == typeof(ValidatedOptions)).Should().Be(1);
    }

    // D-02: Same TOptions registered twice, second one with transform
    [Fact]
    public void AddVKBlockOptions_WhenCalledTwiceSecondWithTransform_ReplacesSingletonAndFactory()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original"
            })
            .Build();

        // Act
        var first = _services.AddVKBlockOptions<ValidatedOptions>(config);
        var second = _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "Modified" });
        using var provider = _services.BuildServiceProvider();

        // Assert
        first.RequiredValue.Should().Be("Original");
        second.RequiredValue.Should().Be("Modified");

        provider.GetRequiredService<ValidatedOptions>().RequiredValue.Should().Be("Modified");
        provider.GetRequiredService<IOptions<ValidatedOptions>>().Value.RequiredValue.Should().Be("Modified");
    }

    // D-03: Same TOptions registered sequentially multiple times, verifying that chained transforms apply cumulatively, and the final instance reflects the state of the last registration
    [Fact]
    public void AddVKBlockOptions_WhenCalledThriceWithTransforms_AppliesCumulativeTransforms()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Original",
                ["Validated:NumberValue"] = "1"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "Step2" });
        _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { NumberValue = 100 });
        using var provider = _services.BuildServiceProvider();

        // Assert
        var resolved = provider.GetRequiredService<ValidatedOptions>();
        resolved.RequiredValue.Should().Be("Step2");
        resolved.NumberValue.Should().Be(100);
    }

    // D-04: Different TOptions types each registered once
    [Fact]
    public void AddVKBlockOptions_WhenDifferentTypesRegistered_DoNotInterfere()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Test:Value"] = "TestVal",
                ["Validated:RequiredValue"] = "ValVal"
            })
            .Build();

        // Act
        var testResult = _services.AddVKBlockOptions<TestOptions>(config);
        var validatedResult = _services.AddVKBlockOptions<ValidatedOptions>(config);

        // Assert
        testResult.Value.Should().Be("TestVal");
        validatedResult.RequiredValue.Should().Be("ValVal");
    }

    #endregion

    #region E. DI Lifecycle and Resolve Patterns

    // E-01: Direct injection of TOptions works
    [Fact]
    public void AddVKBlockOptions_ShouldAllowDirectInjectionOfTOptions()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var resolved = provider.GetRequiredService<ValidatedOptions>();
        resolved.RequiredValue.Should().Be("Exists");
    }

    // E-02: IOptions<TOptions>.Value works
    [Fact]
    public void AddVKBlockOptions_ShouldAllowIOptionsInjection()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists"
            })
            .Build();

        // Act
        var bound = _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var resolved = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        resolved.Should().BeSameAs(bound);
    }

    // E-03: IOptionsMonitor<TOptions>.CurrentValue works
    [Fact]
    public void AddVKBlockOptions_ShouldAllowIOptionsMonitorInjection()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists"
            })
            .Build();

        // Act
        var bound = _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var resolved = provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>().CurrentValue;
        resolved.Should().BeSameAs(bound);
    }

    // E-04: IOptionsSnapshot<TOptions>.Value works
    [Fact]
    public void AddVKBlockOptions_ShouldAllowIOptionsSnapshotInjectionWithinScope()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists"
            })
            .Build();

        // Act
        var bound = _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Assert
        var resolved = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<ValidatedOptions>>().Value;
        resolved.Should().BeSameAs(bound);
    }

    // E-05: Registered TOptions singleton resolved twice returns the exact same instance (not reconstructed)
    [Fact]
    public void AddVKBlockOptions_ShouldReturnSameSingletonInstanceOnMultipleResolutions()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Exists"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        var instance1 = provider.GetRequiredService<ValidatedOptions>();
        var instance2 = provider.GetRequiredService<ValidatedOptions>();

        // Assert
        instance1.Should().BeSameAs(instance2);
    }

    // E-06: GetVKBlockOptions and GetVKServiceInstance return bound and transformed instances synchronously during configuration
    [Fact]
    public void AddVKBlockOptions_GetVKBlockOptionsAndGetVKServiceInstance_ReturnBoundAndTransformedInstance()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Initial",
                ["Validated:NumberValue"] = "10"
            })
            .Build();

        // Act 1: Initial registration
        var bound = _services.AddVKBlockOptions<ValidatedOptions>(config);

        // Assert 1
        _services.GetVKBlockOptions<ValidatedOptions>().Should().BeSameAs(bound);
        _services.GetVKServiceInstance<ValidatedOptions>().Should().BeSameAs(bound);

        // Act 2: Re-registration with transform
        var transformed = _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { RequiredValue = "Updated" });

        // Assert 2
        _services.GetVKBlockOptions<ValidatedOptions>().Should().BeSameAs(transformed);
        _services.GetVKServiceInstance<ValidatedOptions>().Should().BeSameAs(transformed);
    }

    #endregion

    #region F. Boundary & Guard Conditions

    // F-01: services = null
    [Fact]
    public void AddVKBlockOptions_WhenServicesIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        IServiceCollection nullServices = null!;
        var config = new ConfigurationBuilder().Build();

        // Act
        Action act = () => nullServices.AddVKBlockOptions<ValidatedOptions>(config);

        // Assert
        act.Should().Throw<ArgumentNullException>().And.ParamName.Should().Be("services");
    }

    // F-02: configuration = null
    [Fact]
    public void AddVKBlockOptions_WhenConfigurationIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        IConfiguration nullConfig = null!;

        // Act
        Action act = () => _services.AddVKBlockOptions<ValidatedOptions>(nullConfig);

        // Assert
        act.Should().Throw<ArgumentNullException>().And.ParamName.Should().Be("configuration");
    }

    // F-03: SectionName returns an empty string or whitespace
    // An empty SectionName is a developer implementation error, and the framework should throw an ArgumentException at the entry point using VKGuard.
    [Fact]
    public void AddVKBlockOptions_WhenSectionNameIsEmpty_ThrowsArgumentException()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        Action act = () => _services.AddVKBlockOptions<EmptySectionOptions>(config);

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*Options SectionName cannot be null or empty.*");
    }

    // F-04: Mismatched configuration value types
    // In modern .NET Configuration, Get<T>() throws an InvalidOperationException during the binding phase when encountering an unconvertible data type (e.g., converting "not-a-number" to an int). If the configuration framework does not throw, it will eventually be intercepted by the validation chain.
    [Fact]
    public void AddVKBlockOptions_WhenConfigurationValueTypeMismatched_ThrowsException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "not-a-number" // Violates the int data type constraint
            })
            .Build();

        // Act
        Action act = () => _services.AddVKBlockOptions<ValidatedOptions>(config);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    // F-05: transform is null and section does not exist
    [Fact]
    public void AddVKBlockOptions_WhenTransformIsNullAndSectionDoesNotExist_ThrowsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config, transform: null);
        using var provider = _services.BuildServiceProvider();

        // Assert
        var act = () => _ = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        act.Should().Throw<OptionsValidationException>();
    }

    #endregion

    #region G. Startup Integration Tests

    // G-01: ValidateOnStart is triggered during Host startup
    // Verifies that options configured with ValidateOnStart() immediately throw an OptionsValidationException during application startup when building and starting the generic Host (IHost), rather than waiting for the first business consumption.
    [Fact]
    public async Task AddVKBlockOptions_ValidateOnStart_TriggersValidationOnHostStartup()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "" // Violates the [Required] field constraint
            })
            .Build();

        var host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddVKBlockOptions<ValidatedOptions>(config);
            })
            .Build();

        // Act
        Func<Task> act = () => host.StartAsync();

        // Assert
        await act.Should().ThrowAsync<OptionsValidationException>();
    }

    #endregion

    #region H. Core Immutable & Injection Contracts

    // H-01: sealed record + required + init properties can be parsed and bound successfully
    [Fact]
    public void AddVKBlockOptions_WhenUsingSealedRecordWithRequiredInit_BindsSuccessfully()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RequiredInit:RequiredValue"] = "ImmutableValue",
                ["RequiredInit:NumberValue"] = "99"
            })
            .Build();

        // Act
        var result = _services.AddVKBlockOptions<RequiredInitOptions>(config);
        using var provider = _services.BuildServiceProvider();

        // Assert
        result.RequiredValue.Should().Be("ImmutableValue");
        result.NumberValue.Should().Be(99);

        var resolved = provider.GetRequiredService<RequiredInitOptions>();
        resolved.RequiredValue.Should().Be("ImmutableValue");
        resolved.NumberValue.Should().Be(99);
    }

    // H-02: Three main resolution patterns return the exact same singleton reference (direct injection, IOptions<T>, and IOptionsMonitor<T>)
    [Fact]
    public void AddVKBlockOptions_ThreeResolutionPatterns_ReturnExactSameInstance()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "ReferenceChecking"
            })
            .Build();

        // Act
        var original = _services.AddVKBlockOptions<ValidatedOptions>(config);
        using var provider = _services.BuildServiceProvider();

        var direct = provider.GetRequiredService<ValidatedOptions>();
        var viaOpts = provider.GetRequiredService<IOptions<ValidatedOptions>>().Value;
        var viaMonitor = provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>().CurrentValue;

        // Assert
        direct.Should().BeSameAs(original);
        viaOpts.Should().BeSameAs(original);
        viaMonitor.Should().BeSameAs(original);
    }

    // H-03: Negative guard ensuring TOptions is never registered as a raw ImplementationInstance
    //       (prevents regressions that would bypass BlockOptionsFactory validation on direct or keyed injection)
    [Fact]
    public void AddVKBlockOptions_ShouldNotRegisterRawImplementationInstance_ForDirectOrKeyedOptions()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Valid",
                ["Validated:NumberValue"] = "1"
            })
            .Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config);
        _services.AddVKBlockOptions<ValidatedOptions>(config, opt => opt with { NumberValue = 2 });
        _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");
        _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key", opt => opt with { NumberValue = 3 });

        // Assert
        var directDescriptor = _services.Single(d => d.ServiceType == typeof(ValidatedOptions) && !d.IsKeyedService);
        directDescriptor.ImplementationInstance.Should().BeNull();
        directDescriptor.ImplementationFactory.Should().NotBeNull();

        var keyedDescriptor = _services.Single(d => d.ServiceType == typeof(ValidatedOptions) && d.IsKeyedService && Equals(d.ServiceKey, "my-key"));
        keyedDescriptor.KeyedImplementationInstance.Should().BeNull();
        keyedDescriptor.KeyedImplementationFactory.Should().NotBeNull();
    }

    #endregion

    #region Keyed Options Registration Tests

    [Fact]
    public void AddVKBlockOptions_Keyed_FromConfiguration_ShouldBindAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "KeyedValue",
                ["Validated:NumberValue"] = "100"
            })
            .Build();

        // Act
        var options = _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");

        // Assert
        options.RequiredValue.Should().Be("KeyedValue");
        options.NumberValue.Should().Be(100);

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredKeyedService<ValidatedOptions>("my-key").Should().BeSameAs(options);
        provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>().Get("my-key").Should().BeSameAs(options);
        provider.GetRequiredService<IOptionsSnapshot<ValidatedOptions>>().Get("my-key").Should().BeSameAs(options);
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_WithTransform_ShouldConfigureAndRegister()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        var options = _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key", o => o with { RequiredValue = "Transformed" });

        // Assert
        options.RequiredValue.Should().Be("Transformed");

        var provider = _services.BuildServiceProvider();
        provider.GetRequiredKeyedService<ValidatedOptions>("my-key").Should().BeSameAs(options);
        provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>().Get("my-key").Should().BeSameAs(options);
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_IsIdempotent()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");
        var countBefore = _services.Count;
        _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");

        // Assert
        _services.Count.Should().Be(countBefore);
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_WithTransform_OnReRegistration_ReplacesInstance()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();

        // Act
        var first = _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");
        var second = _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key", o => o with { RequiredValue = "ReRegistered" });

        // Assert
        second.RequiredValue.Should().Be("ReRegistered");
        var provider = _services.BuildServiceProvider();
        provider.GetRequiredKeyedService<ValidatedOptions>("my-key").Should().BeSameAs(second);
        provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>().Get("my-key").Should().BeSameAs(second);
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_WhenDirectInjectionAndValidationFails_ThrowsOptionsValidationException()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "", // violates [Required]
                ["Validated:NumberValue"] = "-5" // violates CustomValidatedOptionsValidator
            })
            .Build();

        _services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();

        using var provider = _services.BuildServiceProvider();

        // Act
        var act = () => _ = provider.GetRequiredKeyedService<ValidatedOptions>("my-key");

        // Assert
        var ex = act.Should().Throw<OptionsValidationException>().Which;
        ex.Failures.Should().Contain(f => f.Contains("RequiredValue"));
        ex.Failures.Should().Contain("NumberValue must be positive.");
    }

    [Fact]
    public void AddVKBlockOptions_Keyed_WithMultipleKeys_ValidatesAndResolvesEachKeyIndependently()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "Base",
                ["Validated:NumberValue"] = "1"
            })
            .Build();

        var validA = _services.AddVKBlockOptions<ValidatedOptions>(config, "key-valid-a", opt => opt with { RequiredValue = "ValidA", NumberValue = 10 });
        var validB = _services.AddVKBlockOptions<ValidatedOptions>(config, "key-valid-b", opt => opt with { RequiredValue = "ValidB", NumberValue = 20 });
        _services.AddVKBlockOptions<ValidatedOptions>(config, "key-invalid", opt => opt with { RequiredValue = "", NumberValue = -5 });
        _services.AddSingleton<IValidateOptions<ValidatedOptions>, CustomValidatedOptionsValidator>();

        using var provider = _services.BuildServiceProvider();
        var monitor = provider.GetRequiredService<IOptionsMonitor<ValidatedOptions>>();

        // Act & Assert — valid keys resolve independently and match IOptionsMonitor
        var resolvedA = provider.GetRequiredKeyedService<ValidatedOptions>("key-valid-a");
        var resolvedB = provider.GetRequiredKeyedService<ValidatedOptions>("key-valid-b");

        resolvedA.Should().BeSameAs(validA);
        resolvedA.Should().BeSameAs(monitor.Get("key-valid-a"));
        resolvedB.Should().BeSameAs(validB);
        resolvedB.Should().BeSameAs(monitor.Get("key-valid-b"));
        resolvedA.Should().NotBeSameAs(resolvedB);

        // Act & Assert — invalid key fails independently through BlockOptionsFactory
        var actInvalid = () => _ = provider.GetRequiredKeyedService<ValidatedOptions>("key-invalid");
        var ex = actInvalid.Should().Throw<OptionsValidationException>().Which;
        ex.Failures.Should().Contain(f => f.Contains("RequiredValue"));
        ex.Failures.Should().Contain("NumberValue must be positive.");
    }

    [Fact]
    public async Task AddVKBlockOptions_Keyed_ValidateOnStart_TriggersValidationOnHostStartup()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Validated:RequiredValue"] = "" // Violates the [Required] field constraint
            })
            .Build();

        var host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddVKBlockOptions<ValidatedOptions>(config, "my-key");
            })
            .Build();

        // Act
        Func<Task> act = () => host.StartAsync();

        // Assert
        await act.Should().ThrowAsync<OptionsValidationException>();
    }

    #endregion

    #region Helper Classes & Mocks

    private sealed record ValidatedOptions : IVKBlockOptions
    {
        public static string SectionName => "Validated";

        [System.ComponentModel.DataAnnotations.Required]
        public string RequiredValue { get; init; } = "";

        public int NumberValue { get; init; } = 0;
    }

    private sealed record RequiredInitOptions : IVKBlockOptions
    {
        public static string SectionName => "RequiredInit";

        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
        public RequiredInitOptions()
        {
        }

        public required string RequiredValue { get; init; } = "";
        public required int NumberValue { get; init; } = 0;
    }

    private sealed class CustomValidatedOptionsValidator : IValidateOptions<ValidatedOptions>
    {
        public ValidateOptionsResult Validate(string? name, ValidatedOptions options)
        {
            if (options.NumberValue < 0)
            {
                return ValidateOptionsResult.Fail("NumberValue must be positive.");
            }
            return ValidateOptionsResult.Success;
        }
    }

    private sealed record EmptySectionOptions : IVKBlockOptions
    {
        public static string SectionName => ""; // Empty Section

        [System.ComponentModel.DataAnnotations.Required]
        public string RequiredValue { get; init; } = "";
    }

    private sealed class MockFailureValidator : IValidateOptions<ValidatedOptions>
    {
        private readonly string _error;
        public MockFailureValidator(string error) => _error = error;

        public ValidateOptionsResult Validate(string? name, ValidatedOptions options)
        {
            return ValidateOptionsResult.Fail(_error);
        }
    }

    private sealed class MockSuccessValidator : IValidateOptions<ValidatedOptions>
    {
        public ValidateOptionsResult Validate(string? name, ValidatedOptions options)
        {
            return ValidateOptionsResult.Success;
        }
    }

    #endregion
}
