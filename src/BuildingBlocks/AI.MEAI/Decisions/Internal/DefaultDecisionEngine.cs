using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Decisions.Internal;

/// <summary>
/// Default <see cref="IVKDecisionEngine"/> implementation delegating native Decisions requests
/// to the matching <see cref="IVKMEAIProviderAdapter"/> with provider credential and HTTP client resolution.
/// </summary>
internal sealed class DefaultDecisionEngine(
    VKAIMEAIOptions options,
    IHttpClientFactory httpClientFactory,
    IEnumerable<IVKMEAIProviderAdapter> providerAdapters,
    IVKAICredentialResolver? credentialResolver = null,
    TimeProvider? timeProvider = null)
    : IVKDecisionEngine
{
    private readonly VKAIMEAIOptions _options = VKGuard.NotNull(options);
    private readonly IHttpClientFactory _httpClientFactory = VKGuard.NotNull(httpClientFactory);
    private readonly IReadOnlyList<IVKMEAIProviderAdapter> _providerAdapters = [.. VKGuard.NotNull(providerAdapters)];
    private readonly IVKAICredentialResolver? _credentialResolver = credentialResolver;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async ValueTask<VKResult<VKDecisionResponse>> EvaluateAsync(
        VKDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);

        if (request.Questions.Count == 0)
        {
            return VKResult.Failure<VKDecisionResponse>(VKAIErrors.InvalidRequest("At least one decision question is required."));
        }

        VKResult<VKAIMEAIProviderSettings> settingsResult = await ResolveProviderSettingsAsync(request, cancellationToken)
            .ConfigureAwait(false);
        if (settingsResult.IsFailure)
        {
            return VKResult.Failure<VKDecisionResponse>(settingsResult.FirstError);
        }

        VKAIMEAIProviderSettings settings = settingsResult.Value;
        IVKMEAIProviderAdapter? adapter = _providerAdapters.FirstOrDefault(a => a.Provider == settings.Provider);
        if (adapter is null)
        {
            return VKResult.Failure<VKDecisionResponse>(VKAIErrors.DecisionsNotSupported);
        }

        HttpClient httpClient = _httpClientFactory.CreateClient(
            VKAIMEAIDiagnosticsConstants.GetHttpClientName(settings.Provider));

        try
        {
            return await adapter.EvaluateDecisionsAsync(
                    settings,
                    httpClient,
                    request,
                    _timeProvider,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKDecisionResponse>(ex, _timeProvider, _providerAdapters);
        }
    }

    private async ValueTask<VKResult<VKAIMEAIProviderSettings>> ResolveProviderSettingsAsync(
        VKDecisionRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Candidate is { } candidate)
        {
            if (!Enum.TryParse<VKAIProviderType>(candidate.Provider, ignoreCase: true, out VKAIProviderType providerType))
            {
                return VKResult.Failure<VKAIMEAIProviderSettings>(VKAIErrors.DecisionsNotSupported);
            }

            VKAIMEAIProviderSettings? baseSettings = TryResolveOptionalSettings(request.ProviderKey ?? (object)providerType);
            VKSensitiveString? apiKey = baseSettings?.ApiKey;

            if (!string.IsNullOrWhiteSpace(candidate.CredentialRef) && _credentialResolver is not null)
            {
                VKAIScopeKey scopeKey = request.ScopeKey ?? new VKAIScopeKey(candidate.ConnectionId);
                VKResult<VKSensitiveString> credResult = await _credentialResolver
                    .ResolveAsync(scopeKey, candidate.CredentialRef, cancellationToken)
                    .ConfigureAwait(false);
                if (credResult.IsFailure)
                {
                    return VKResult.Failure<VKAIMEAIProviderSettings>(credResult.FirstError);
                }

                apiKey = credResult.Value;
            }

            return VKResult.Success(new VKAIMEAIProviderSettings
            {
                Provider = providerType,
                ApiKey = apiKey,
                Endpoint = candidate.Endpoint?.ToString() ?? baseSettings?.Endpoint,
                DecisionModelId = request.ModelId ?? candidate.ModelId,
                ChatModelId = baseSettings?.ChatModelId,
                OrganizationId = baseSettings?.OrganizationId,
                ProjectId = baseSettings?.ProjectId,
                Deployments = baseSettings?.Deployments ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            });
        }

        if (_options.ProviderSettings.Count == 0)
        {
            return VKResult.Failure<VKAIMEAIProviderSettings>(VKAIErrors.DecisionsNotConfigured);
        }

        try
        {
            VKAIMEAIProviderSettings resolved = VKAIMEAIBlock
                .ResolveCanonicalProviderOptions(_options, request.ProviderKey)
                .Settings;

            if (!string.IsNullOrWhiteSpace(request.ModelId))
            {
                resolved = resolved with { DecisionModelId = request.ModelId };
            }

            return VKResult.Success(resolved);
        }
        catch (NotSupportedException)
        {
            return VKResult.Failure<VKAIMEAIProviderSettings>(VKAIErrors.DecisionsNotSupported);
        }
    }

    private VKAIMEAIProviderSettings? TryResolveOptionalSettings(object? serviceKey)
    {
        if (_options.ProviderSettings.Count == 0)
        {
            return null;
        }

        try
        {
            return VKAIMEAIBlock.ResolveCanonicalProviderOptions(_options, serviceKey).Settings;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
