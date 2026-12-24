using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using VK.Blocks.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Capability.Internal;

/// <summary>
/// EF Core implementation of <see cref="IVKAICapabilityService"/>.
/// Evaluates per-modality AI availability and manages tenant capability-to-connection bindings
/// without silently falling back to unsupported providers (such as Ollama for STT/TTS).
/// </summary>
internal sealed class AICapabilityService(
    DbContext dbContext,
    IVKGuidGenerator guidGenerator,
    TimeProvider? timeProvider = null,
    IVKAIStaticProviderCatalog? staticProviderCatalog = null,
    VKTranscriptionOptions? transcriptionOptions = null,
    VKSpeechOptions? speechOptions = null) : IVKAICapabilityService
{
    private readonly DbContext _dbContext = VKGuard.NotNull(dbContext);
    private readonly IVKGuidGenerator _guidGenerator = VKGuard.NotNull(guidGenerator);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly IVKAIStaticProviderCatalog? _staticProviderCatalog = staticProviderCatalog;
    private readonly VKTranscriptionOptions? _transcriptionOptions = transcriptionOptions;
    private readonly VKSpeechOptions? _speechOptions = speechOptions;

    public async Task<VKResult<VKAICapabilitiesSnapshot>> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connections = await _dbContext.Set<VKAIConnectionEntity>()
            .AsNoTracking()
            .OrderByDescending(c => c.IsDefault)
            .ThenByDescending(c => c.UpdatedAt ?? c.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var bindings = await _dbContext.Set<VKAICapabilityBindingEntity>()
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var bindingMap = bindings
            .GroupBy(b => b.Capability)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt).First());

        var chat = EvaluateCapability(VKAICapability.Chat, bindingMap, connections);
        var stt = EvaluateCapability(VKAICapability.Stt, bindingMap, connections);
        var tts = EvaluateCapability(VKAICapability.Tts, bindingMap, connections);
        var embedding = EvaluateCapability(VKAICapability.Embedding, bindingMap, connections);
        var image = EvaluateCapability(VKAICapability.Image, bindingMap, connections);

        return VKResult.Success(new VKAICapabilitiesSnapshot
        {
            Chat = chat,
            Stt = stt,
            Tts = tts,
            Embedding = embedding,
            Image = image,
            All = [chat, stt, tts, embedding, image]
        });
    }

    public async Task<VKResult<VKAICapabilityStatus>> UpsertBindingAsync(
        VKAICapability capability,
        VKUpsertAICapabilityBindingRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        VKGuard.NotNull(request);

        VKAIConnectionEntity? boundConnection = null;
        if (request.ConnectionId.HasValue)
        {
            boundConnection = await _dbContext.Set<VKAIConnectionEntity>()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.ConnectionId.Value, cancellationToken)
                .ConfigureAwait(false);

            if (boundConnection is null)
            {
                return VKResult.Failure<VKAICapabilityStatus>(
                    VKError.NotFound("AISynapse.ConnectionNotFound", $"AI connection '{request.ConnectionId.Value}' was not found."));
            }

            if (!TryParseProvider(boundConnection.Provider, out var provider))
            {
                return VKResult.Failure<VKAICapabilityStatus>(
                    VKAISynapseErrors.CreateInvalidConnectionProvider(boundConnection.Name));
            }

            if (!SupportsCapability(provider, capability))
            {
                return VKResult.Failure<VKAICapabilityStatus>(
                    VKAISynapseErrors.CreateUnsupportedCapability(provider, ToSlotName(capability)));
            }
        }

        var now = _timeProvider.GetUtcNow();
        var bindingSet = _dbContext.Set<VKAICapabilityBindingEntity>();
        var existing = await bindingSet
            .AsTracking()
            .FirstOrDefaultAsync(b => b.Capability == capability, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            existing = new VKAICapabilityBindingEntity
            {
                Id = _guidGenerator.Create(),
                Capability = capability,
                ConnectionId = request.ConnectionId,
                ModelId = NormalizeOptional(request.ModelId),
                Voice = NormalizeOptional(request.Voice),
                IsEnabled = request.IsEnabled,
                CreatedAt = now,
                UpdatedAt = now
            };

            await bindingSet.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.ConnectionId = request.ConnectionId;
            existing.ModelId = NormalizeOptional(request.ModelId);
            existing.Voice = NormalizeOptional(request.Voice);
            existing.IsEnabled = request.IsEnabled;
            existing.UpdatedAt = now;
        }

        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        List<VKAIConnectionEntity> connections = boundConnection is not null
            ? [boundConnection]
            : await _dbContext.Set<VKAIConnectionEntity>()
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

        var bindingMap = new Dictionary<VKAICapability, VKAICapabilityBindingEntity> { [capability] = existing };
        return VKResult.Success(EvaluateCapability(capability, bindingMap, connections));
    }

    public async Task<VKResult> ClearBindingAsync(VKAICapability capability, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bindingSet = _dbContext.Set<VKAICapabilityBindingEntity>();
        var existing = await bindingSet
            .AsTracking()
            .Where(b => b.Capability == capability)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (existing.Count > 0)
        {
            bindingSet.RemoveRange(existing);
            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return VKResult.Success();
    }

    public async Task<VKResult<VKResolvedAICapabilityBinding>> ResolveRequiredAsync(
        VKAICapability capability,
        VKAIProviderType? explicitProvider = null,
        string? explicitModelId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (explicitProvider.HasValue && !SupportsCapability(explicitProvider.Value, capability))
        {
            return VKResult.Failure<VKResolvedAICapabilityBinding>(
                VKAISynapseErrors.CreateCapabilityNotConfigured(
                    ToSlotName(capability),
                    $"Provider '{explicitProvider.Value}' does not support '{ToSlotName(capability)}'."));
        }

        var capabilitiesResult = await GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        if (capabilitiesResult.IsFailure)
        {
            return VKResult.Failure<VKResolvedAICapabilityBinding>(capabilitiesResult.Errors);
        }

        var status = capability switch
        {
            VKAICapability.Chat => capabilitiesResult.Value.Chat,
            VKAICapability.Stt => capabilitiesResult.Value.Stt,
            VKAICapability.Tts => capabilitiesResult.Value.Tts,
            VKAICapability.Embedding => capabilitiesResult.Value.Embedding,
            VKAICapability.Image => capabilitiesResult.Value.Image,
            _ => capabilitiesResult.Value.Chat
        };

        if (explicitProvider.HasValue &&
            (!status.Available || status.Provider != explicitProvider.Value || string.IsNullOrWhiteSpace(status.ConnectionId)))
        {
            var matchedConnection = await FindUsableConnectionByProviderAsync(capability, explicitProvider.Value, cancellationToken)
                .ConfigureAwait(false);
            if (matchedConnection is not null)
            {
                return VKResult.Success(new VKResolvedAICapabilityBinding
                {
                    Capability = capability,
                    Provider = explicitProvider.Value,
                    ModelId = NormalizeOptional(explicitModelId) ?? NormalizeOptional(matchedConnection.ModelId),
                    Voice = status.Provider == explicitProvider.Value ? status.Voice : null,
                    ConnectionId = matchedConnection.Id
                });
            }

            if (_staticProviderCatalog?.HasStaticProviderCredentials(explicitProvider.Value) == true)
            {
                return VKResult.Success(new VKResolvedAICapabilityBinding
                {
                    Capability = capability,
                    Provider = explicitProvider.Value,
                    ModelId = NormalizeOptional(explicitModelId)
                });
            }

            if (!status.Available || status.Provider != explicitProvider.Value)
            {
                return VKResult.Failure<VKResolvedAICapabilityBinding>(
                    VKAISynapseErrors.CreateCapabilityNotConfigured(
                        ToSlotName(capability),
                        $"No enabled AI connection or static configuration is available for provider '{explicitProvider.Value}' on capability '{ToSlotName(capability)}'."));
            }
        }

        if (!status.Available)
        {
            return VKResult.Failure<VKResolvedAICapabilityBinding>(
                VKAISynapseErrors.CreateCapabilityNotConfigured(
                    ToSlotName(capability),
                    status.Reason ?? $"Capability '{ToSlotName(capability)}' is not configured."));
        }

        Guid? parsedConnId = Guid.TryParse(status.ConnectionId, out var cid) ? cid : null;
        return VKResult.Success(new VKResolvedAICapabilityBinding
        {
            Capability = capability,
            Provider = status.Provider ?? explicitProvider,
            ModelId = NormalizeOptional(explicitModelId) ?? status.ModelId,
            Voice = status.Voice,
            ConnectionId = parsedConnId
        });
    }

    private VKAICapabilityStatus EvaluateCapability(
        VKAICapability capability,
        Dictionary<VKAICapability, VKAICapabilityBindingEntity> bindings,
        List<VKAIConnectionEntity> connections)
    {
        var slotName = ToSlotName(capability);

        // 1. Explicit tenant capability binding takes top precedence
        if (bindings.TryGetValue(capability, out var binding))
        {
            if (!binding.IsEnabled)
            {
                return Unavailable(slotName, isEnabled: false, reason: $"Capability '{slotName}' is disabled.");
            }

            if (binding.ConnectionId.HasValue)
            {
                var conn = connections.FirstOrDefault(c => c.Id == binding.ConnectionId.Value);
                if (conn is null)
                {
                    return Unavailable(slotName, isEnabled: true, reason: $"The AI connection bound to '{slotName}' no longer exists.");
                }

                return EvaluateConnectionForCapability(slotName, capability, conn, binding.ModelId, binding.Voice);
            }

            return Unavailable(slotName, isEnabled: true, reason: $"No AI connection is bound to '{slotName}'.");
        }

        // 2. Convenience fallback for Chat only: use the tenant's default (or most recently updated usable) enabled connection
        if (capability == VKAICapability.Chat)
        {
            var enabledConnections = connections.Where(c => c.Enabled).ToList();
            var defaultConn = enabledConnections.FirstOrDefault(c => c.IsDefault)
                ?? enabledConnections.FirstOrDefault(c => EvaluateConnectionForCapability(slotName, capability, c, overrideModelId: null, voice: null).Available)
                ?? enabledConnections.FirstOrDefault();

            if (defaultConn is not null)
            {
                return EvaluateConnectionForCapability(slotName, capability, defaultConn, overrideModelId: null, voice: null);
            }

            // Static hosted fallback for Chat only when explicitly configured with credentials/endpoint
            if (_staticProviderCatalog is not null &&
                _staticProviderCatalog.TryResolveDefaultStaticChatProvider(out var staticChatProvider, out var staticChatModel))
            {
                return new VKAICapabilityStatus
                {
                    Capability = slotName,
                    Available = true,
                    IsEnabled = true,
                    Provider = staticChatProvider,
                    ModelId = staticChatModel
                };
            }

            return Unavailable(slotName, isEnabled: true, reason: "No AI connection is configured or enabled for chat.");
        }

        // 3. Static hosted fallback for STT / TTS only when explicitly configured with valid credentials
        if (capability == VKAICapability.Stt &&
            _transcriptionOptions?.Provider is { } staticSttProvider &&
            SupportsCapability(staticSttProvider, VKAICapability.Stt) &&
            _staticProviderCatalog?.HasStaticProviderCredentials(staticSttProvider) == true)
        {
            return new VKAICapabilityStatus
            {
                Capability = slotName,
                Available = true,
                IsEnabled = true,
                Provider = staticSttProvider,
                ModelId = _transcriptionOptions.ModelId
            };
        }

        if (capability == VKAICapability.Tts &&
            _speechOptions?.Provider is { } staticTtsProvider &&
            SupportsCapability(staticTtsProvider, VKAICapability.Tts) &&
            _staticProviderCatalog?.HasStaticProviderCredentials(staticTtsProvider) == true)
        {
            return new VKAICapabilityStatus
            {
                Capability = slotName,
                Available = true,
                IsEnabled = true,
                Provider = staticTtsProvider,
                ModelId = _speechOptions.ModelId,
                Voice = _speechOptions.Voice
            };
        }

        // Never silently fall back to an unrelated default Chat provider (such as Ollama) for STT/TTS/Image/Embedding.
        return Unavailable(slotName, isEnabled: true, reason: $"No AI connection is bound to '{slotName}'.");
    }

    private static VKAICapabilityStatus EvaluateConnectionForCapability(
        string slotName,
        VKAICapability capability,
        VKAIConnectionEntity conn,
        string? overrideModelId,
        string? voice)
    {
        if (!conn.Enabled)
        {
            return Unavailable(
                slotName,
                isEnabled: true,
                reason: $"Connection '{conn.Name}' is disabled.",
                connectionId: conn.Id.ToString(),
                connectionName: conn.Name);
        }

        if (!TryParseProvider(conn.Provider, out var provider))
        {
            return Unavailable(
                slotName,
                isEnabled: true,
                reason: $"Connection '{conn.Name}' has no valid provider configured.",
                connectionId: conn.Id.ToString(),
                connectionName: conn.Name);
        }

        if (!SupportsCapability(provider, capability))
        {
            return Unavailable(
                slotName,
                isEnabled: true,
                reason: $"Provider '{provider}' on connection '{conn.Name}' does not support '{slotName}'.",
                connectionId: conn.Id.ToString(),
                connectionName: conn.Name,
                provider: provider);
        }

        if (RequiresApiKey(provider) && string.IsNullOrWhiteSpace(conn.ApiKey))
        {
            return Unavailable(
                slotName,
                isEnabled: true,
                reason: $"API key is not configured for connection '{conn.Name}'.",
                connectionId: conn.Id.ToString(),
                connectionName: conn.Name,
                provider: provider);
        }

        if (provider == VKAIProviderType.Ollama && string.IsNullOrWhiteSpace(conn.Endpoint))
        {
            return Unavailable(
                slotName,
                isEnabled: true,
                reason: $"Endpoint is not configured for Ollama connection '{conn.Name}'.",
                connectionId: conn.Id.ToString(),
                connectionName: conn.Name,
                provider: provider);
        }

        return new VKAICapabilityStatus
        {
            Capability = slotName,
            Available = true,
            IsEnabled = true,
            ConnectionId = conn.Id.ToString(),
            ConnectionName = conn.Name,
            Provider = provider,
            ModelId = NormalizeOptional(overrideModelId) ?? NormalizeOptional(conn.ModelId),
            Voice = NormalizeOptional(voice)
        };
    }

    internal static bool SupportsCapability(VKAIProviderType provider, VKAICapability capability) => capability switch
    {
        VKAICapability.Chat => provider is VKAIProviderType.OpenAI or VKAIProviderType.AzureOpenAI or VKAIProviderType.Google or VKAIProviderType.Anthropic or VKAIProviderType.Ollama,
        VKAICapability.Stt => provider is VKAIProviderType.OpenAI or VKAIProviderType.AzureOpenAI or VKAIProviderType.Google,
        VKAICapability.Tts => provider is VKAIProviderType.OpenAI or VKAIProviderType.AzureOpenAI or VKAIProviderType.Google or VKAIProviderType.GptSoVits,
        VKAICapability.Embedding => provider is VKAIProviderType.OpenAI or VKAIProviderType.AzureOpenAI or VKAIProviderType.Google or VKAIProviderType.Ollama,
        VKAICapability.Image => provider is VKAIProviderType.OpenAI or VKAIProviderType.AzureOpenAI or VKAIProviderType.Google,
        _ => false
    };

    private async Task<VKAIConnectionEntity?> FindUsableConnectionByProviderAsync(
        VKAICapability capability,
        VKAIProviderType provider,
        CancellationToken cancellationToken)
    {
        var slotName = ToSlotName(capability);
        var connections = await _dbContext.Set<VKAIConnectionEntity>()
            .AsNoTracking()
            .Where(c => c.Enabled)
            .OrderByDescending(c => c.IsDefault)
            .ThenByDescending(c => c.UpdatedAt ?? c.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var conn in connections)
        {
            if (TryParseProvider(conn.Provider, out var connProvider) &&
                connProvider == provider &&
                EvaluateConnectionForCapability(slotName, capability, conn, overrideModelId: null, voice: null).Available)
            {
                return conn;
            }
        }

        return null;
    }

    private static bool RequiresApiKey(VKAIProviderType provider)
        => provider is not VKAIProviderType.Ollama and not VKAIProviderType.GptSoVits;

    private static bool TryParseProvider(string? raw, out VKAIProviderType provider)
    {
        if (!string.IsNullOrWhiteSpace(raw) &&
            Enum.TryParse(raw, ignoreCase: true, out provider) &&
            Enum.IsDefined(provider))
        {
            return true;
        }

        provider = default;
        return false;
    }

    private static string ToSlotName(VKAICapability capability) => capability switch
    {
        VKAICapability.Chat => "chat",
        VKAICapability.Stt => "stt",
        VKAICapability.Tts => "tts",
        VKAICapability.Embedding => "embedding",
        VKAICapability.Image => "image",
        _ => "chat"
    };

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static VKAICapabilityStatus Unavailable(
        string slotName,
        bool isEnabled,
        string reason,
        string? connectionId = null,
        string? connectionName = null,
        VKAIProviderType? provider = null) => new()
    {
        Capability = slotName,
        Available = false,
        IsEnabled = isEnabled,
        ConnectionId = connectionId,
        ConnectionName = connectionName,
        Provider = provider,
        Reason = reason
    };
}
