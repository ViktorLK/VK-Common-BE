using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using VK.Blocks.AI.Synapse.EFCore.Connection.Internal;
using VK.Blocks.AI.Synapse.EFCore.Security.Internal;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.Testing.EntityFramework;
using VK.Blocks.Testing.EntityFramework.Sqlite;
using Xunit;

namespace VK.Blocks.AI.Synapse.EFCore.UnitTests;

public sealed class AIConnectionAndCredentialTests : IAsyncLifetime
{
    private readonly VKEfCoreFixture<TestSynapseDbContext> _fixture;
    private readonly IVKTenantContext _tenantContext = Substitute.For<IVKTenantContext>();
    private readonly EphemeralDataProtectionProvider _dataProtection = new();
    private ServiceProvider _serviceProvider = null!;

    public AIConnectionAndCredentialTests()
    {
#pragma warning disable CA2000
        _fixture = new VKEfCoreFixture<TestSynapseDbContext>(new VKSqliteDatabaseProvider());
#pragma warning restore CA2000
        _tenantContext.IsResolved.Returns(true);
        _tenantContext.TenantId.Returns(new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")));
    }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        var services = new ServiceCollection();
        services.AddScoped<DbContext>(_ => _fixture.CreateDbContext());
        services.AddScoped<IVKTenantContext>(_ => _tenantContext);
        _serviceProvider = services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        if (_serviceProvider is not null)
        {
            await _serviceProvider.DisposeAsync();
        }
        await _fixture.DisposeAsync();
    }

    private AIConnectionStore CreateConnectionStore() => new(
        _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
        TimeProvider.System,
        NullLogger<AIConnectionStore>.Instance);

    private AICredentialResolver CreateCredentialResolver() => new(
        _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
        _dataProtection,
        TimeProvider.System,
        NullLogger<AICredentialResolver>.Instance);

    [Fact]
    public async Task GetConnectionListAsync_WhenTenantUnresolved_ShouldReturnEmptySuccess()
    {
        _tenantContext.IsResolved.Returns(false);
        var store = CreateConnectionStore();

        var res = await store.GetConnectionListAsync();

        Assert.True(res.IsSuccess);
        Assert.Empty(res.Value!);
    }

    [Fact]
    public async Task GetConnectionListAsync_ShouldOrderDefaultFirstAndMapDatabaseCredentialRef()
    {
        var protector = _dataProtection.CreateProtector(VKAISynapseCredentialConstants.ProtectorPurpose);
        var idRegular = Guid.NewGuid();
        var idDefault = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Connections.AddRange(
                new VKAIConnectionEntity
                {
                    TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                    Id = idRegular,
                    Name = "Secondary",
                    IsDefault = false,
                    Provider = nameof(VKAIProviderType.OpenAI),
                    ModelId = "gpt-4o-mini",
                    ApiKey = protector.Protect("sk-regular-key"),
                    CreatedAt = new DateTimeOffset(2026, 6, 2, 0, 0, 0, TimeSpan.Zero)
                },
                new VKAIConnectionEntity
                {
                    TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                    Id = idDefault,
                    Name = "Primary",
                    IsDefault = true,
                    Provider = nameof(VKAIProviderType.Google),
                    ModelId = "gemini-2.5-pro",
                    ApiKey = protector.Protect("AIza-primary-key"),
                    CreatedAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)
                });
            await db.SaveChangesAsync();
        }

        var store = CreateConnectionStore();
        var res = await store.GetConnectionListAsync();

        Assert.True(res.IsSuccess);
        var list = res.Value!.ToList();
        Assert.Equal(2, list.Count);
        Assert.Equal("Primary", list[0].Name);
        Assert.Equal(VKAIProviderType.Google, list[0].Provider);
        Assert.Equal($"{VKAISynapseCredentialConstants.DatabaseCredentialPrefix}{idDefault}", list[0].CredentialRef);
        Assert.Equal("true", list[0].Tags["isDefault"]);
    }

    [Fact]
    public async Task GetConnectionListAsync_WithInvalidProvider_ShouldReturnInvalidConfigurationFailure()
    {
        await using (var db = _fixture.CreateDbContext())
        {
            db.Connections.Add(new VKAIConnectionEntity
            {
                TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                Id = Guid.NewGuid(),
                Name = "Broken",
                Provider = "NotARealProvider",
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var res = await CreateConnectionStore().GetConnectionListAsync();

        Assert.True(res.IsFailure);
        Assert.Equal(VKAISynapseErrors.InvalidConfiguration, res.FirstError);
    }

    [Fact]
    public async Task CredentialResolver_ShouldUnprotectValidKeyAndRejectInvalidDisabledOrCorrupted()
    {
        var protector = _dataProtection.CreateProtector(VKAISynapseCredentialConstants.ProtectorPurpose);
        var validId = Guid.NewGuid();
        var disabledId = Guid.NewGuid();
        var corruptId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Connections.AddRange(
                new VKAIConnectionEntity
                {
                    TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                    Id = validId,
                    Name = "Valid",
                    Provider = nameof(VKAIProviderType.OpenAI),
                    ApiKey = protector.Protect("sk-live-secret-12345"),
                    Enabled = true,
                    CreatedAt = DateTimeOffset.UtcNow
                },
                new VKAIConnectionEntity
                {
                    TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                    Id = disabledId,
                    Name = "Disabled",
                    Provider = nameof(VKAIProviderType.OpenAI),
                    ApiKey = protector.Protect("sk-disabled"),
                    Enabled = false,
                    CreatedAt = DateTimeOffset.UtcNow
                },
                new VKAIConnectionEntity
                {
                    TenantId = new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                    Id = corruptId,
                    Name = "Corrupt",
                    Provider = nameof(VKAIProviderType.OpenAI),
                    ApiKey = "not-valid-protected-payload",
                    Enabled = true,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            await db.SaveChangesAsync();
        }

        var resolver = CreateCredentialResolver();
        var scope = new VKAIScopeKey("tenant:tenant-a");

        var ok = await resolver.ResolveAsync(scope, $"{VKAISynapseCredentialConstants.DatabaseCredentialPrefix}{validId}");
        Assert.True(ok.IsSuccess);
        Assert.Equal("sk-live-secret-12345", ok.Value.Reveal());

        var disabled = await resolver.ResolveAsync(scope, $"{VKAISynapseCredentialConstants.DatabaseCredentialPrefix}{disabledId}");
        Assert.True(disabled.IsFailure);
        Assert.Equal(VKAISynapseErrors.UnauthorizedConnection, disabled.FirstError);

        var corrupt = await resolver.ResolveAsync(scope, $"{VKAISynapseCredentialConstants.DatabaseCredentialPrefix}{corruptId}");
        Assert.True(corrupt.IsFailure);
        Assert.Equal(VKAISynapseErrors.UnauthorizedConnection, corrupt.FirstError);

        var badPrefix = await resolver.ResolveAsync(scope, $"env:{validId}");
        Assert.True(badPrefix.IsFailure);
        Assert.Equal(VKAISynapseErrors.UnauthorizedConnection, badPrefix.FirstError);
    }
}
