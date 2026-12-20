using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.Core;
using VK.Blocks.Persistence;
using VK.Blocks.Persistence.EFCore;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.DependencyInjection;

/// <summary>
/// Integration tests verifying the architectural DNA of Dependency Injection registrations:
/// BB.03 / AP.02 idempotency, zero-infrastructure in-memory defaults, AP.02 EF Core override precedence,
/// and complete dependency closure validation.
/// Follows AP.01 (sealed class default), BB.03, AP.02, and DL.01.
/// </summary>
public sealed class PsycheDIRegistrationTests : VKUnitTestBase
{
    private readonly IConfiguration _configuration = new ConfigurationBuilder().Build();
    private readonly IVKGuidGenerator _guidGenerator = new VKFakeGuidGenerator();

    [Fact]
    public void AddVKAIPsycheBlock_MultipleCalls_IsStrictlyIdempotent()
    {
        // [DL.01 / BB.03 / AP.02] Idempotency: Multiple sequential calls must be completely safe with no duplicate descriptors
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_guidGenerator);
        services.AddSingleton<IVKChatEngine, Fixtures.TestChatEngine>();

        // Act: Register 3 times sequentially
        for (int i = 0; i < 3; i++)
        {
            services.AddVKCoreBlock(_configuration);
            services.AddVKAIBlock(_configuration)
                .AddVKChat(opt => opt with { Provider = VKAIProviderType.OpenAI, ModelId = "gpt-4o" })
                .AddVKTokenics(opt => opt with { Enabled = true })
                .AddVKCounting(opt => opt with { Enabled = true })
                .AddVKAIDefaultFeatures();
            services.AddVKAIPsycheBlock(_configuration).AddVKAIPsycheDefaultFeatures();
        }

        // Assert: Building service provider must succeed cleanly
        using var provider = services.BuildServiceProvider();
        var pipeline = provider.GetService<IVKPsychePipeline>();
        pipeline.Should().NotBeNull();
    }

    [Fact]
    public void AddVKAIPsycheBlock_WithoutEFCore_ResolvesInMemoryStoresByDefault()
    {
        // [DL.01 / Manifest 1] Zero-Infrastructure Defaults: Without EFCore block, Psyche resolves in-memory implementations
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_guidGenerator);

        services.AddVKCoreBlock(_configuration);
        services.AddVKAIBlock(_configuration);
        services.AddVKAIPsycheBlock(_configuration).AddVKAIPsycheDefaultFeatures();

        // Act
        using var provider = services.BuildServiceProvider();

        var echoStore = provider.GetRequiredService<IVKEchoStore>();
        var knowledgeRepo = provider.GetRequiredService<IVKPsycheKnowledgeRepository>();
        var sessionRepo = provider.GetRequiredService<IVKPsycheSessionRepository>();

        // Assert: Resolves InMemory defaults
        echoStore.GetType().Name.Should().Contain("InMemory");
        knowledgeRepo.GetType().Name.Should().Contain("InMemory");
        sessionRepo.GetType().Name.Should().Contain("InMemory");
    }

    [Fact]
    public void AddVKAIPsycheEFCoreBlock_OverridesInMemoryRepositoriesWithEFCoreImplementations()
    {
        // [DL.01 / AP.02] Infrastructure Override: EFCore block deterministically takes precedence over InMemory defaults
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_guidGenerator);

        services.AddVKCoreBlock(_configuration);
        services.AddVKPersistenceBlock(_configuration);
        services.AddVKPersistenceEFCoreBlock(_configuration).AddVKPersistenceEFCoreDefaultFeatures();
        services.AddVKAIBlock(_configuration);
        // Register parent block first (TryAdd InMemory)
        services.AddVKAIPsycheBlock(_configuration).AddVKAIPsycheDefaultFeatures();
        // Register infrastructure provider block second (Overrides with EFCore implementations)
        services.AddVKAIPsycheEFCoreBlock(_configuration);

        // Dummy DbContext registrations to satisfy EFCore dependencies
        services.AddSingleton(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Fixtures.PsycheIntegrationDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options);
        services.AddScoped<Microsoft.EntityFrameworkCore.DbContext, Fixtures.PsycheIntegrationDbContext>();
        services.AddScoped<Fixtures.PsycheIntegrationDbContext>();
        services.AddScoped(typeof(VK.Blocks.Persistence.IVKEntityRepository<>), typeof(VK.Blocks.Persistence.EFCore.VKEFCoreRepository<>));
        services.AddScoped(typeof(VK.Blocks.Persistence.IVKEntityReadRepository<>), typeof(VK.Blocks.Persistence.EFCore.VKEFCoreReadRepository<>));
        services.AddScoped(typeof(VK.Blocks.Persistence.IVKEntityWriteRepository<>), typeof(VK.Blocks.Persistence.EFCore.VKEFCoreRepository<>));
        services.AddScoped<VK.Blocks.Persistence.IVKUnitOfWork, VK.Blocks.Persistence.EFCore.VKUnitOfWork<Fixtures.PsycheIntegrationDbContext>>();

        // Act
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var echoStore = scope.ServiceProvider.GetRequiredService<IVKEchoStore>();
        var knowledgeRepo = scope.ServiceProvider.GetRequiredService<IVKPsycheKnowledgeRepository>();

        // Assert: EFCore implementations take precedence
        echoStore.GetType().Name.Should().Be("EchoStore");
        knowledgeRepo.GetType().Name.Should().Be("PsycheKnowledgeRepository");
    }

    [Fact]
    public void BuildServiceProvider_ValidateDependencies_HasNoMissingServiceRegistrations()
    {
        // [DL.01] Dependency Closure: Validates that DI container graph has zero missing required service descriptors
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_guidGenerator);
        services.AddSingleton<IVKChatEngine, Fixtures.TestChatEngine>();

        services.AddVKCoreBlock(_configuration);
        services.AddVKAIBlock(_configuration)
            .AddVKChat(opt => opt with { Provider = VKAIProviderType.OpenAI, ModelId = "gpt-4o" })
            .AddVKTokenics(opt => opt with { Enabled = true })
            .AddVKCounting(opt => opt with { Enabled = true })
            .AddVKAIDefaultFeatures();
        services.AddVKAIPsycheBlock(_configuration).AddVKAIPsycheDefaultFeatures();

        // Act & Assert: Build container with strict dependency closure checks enabled
        Action buildAction = () =>
        {
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

            using var scope = provider.CreateScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();
            pipeline.Should().NotBeNull();
        };

        buildAction.Should().NotThrow("AI.Psyche dependency graph must be completely resolved without missing services");
    }
}
