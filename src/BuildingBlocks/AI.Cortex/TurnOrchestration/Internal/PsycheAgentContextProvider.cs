using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Bridges <see cref="IVKPsychePipeline"/> (in <c>WeaveOnly</c> mode) to <see cref="IVKAgentContextProvider"/>
/// so autonomous agents in <c>AI.AgentFramework</c> can consume Psyche-woven instructions and dialogue history
/// without coupling directly to <c>AI.Psyche</c> (ARCH-01, ARCH-02, AP.01, CS.01, CS.03).
/// </summary>
internal sealed class PsycheAgentContextProvider : IVKAgentContextProvider
{
    private readonly IVKPsychePipeline _psychePipeline;

    public PsycheAgentContextProvider(IVKPsychePipeline psychePipeline)
    {
        _psychePipeline = VKGuard.NotNull(psychePipeline);
    }

    /// <inheritdoc />
    public int Order => 100;

    /// <inheritdoc />
    public async Task<VKResult<VKAgentAdditionalContext>> ProvideContextAsync(
        VKAgentContextRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var sessionId = ResolveSessionId(request);
        var personaId = ResolveTypedId<VKPersonaId>(request.Variables, "PersonaId", static (string s, out VKPersonaId id) => VKPersonaId.TryParse(s, null, out id));
        var profileId = ResolveTypedId<VKProfileId>(request.Variables, "ProfileId", static (string s, out VKProfileId id) => VKProfileId.TryParse(s, null, out id));

        var psycheRequest = new VKPsycheRequest
        {
            UserInput = request.Input,
            CorrelationId = request.TraceId,
            WeaveOnly = true,
            SessionId = sessionId,
            PersonaId = personaId,
            ProfileId = profileId
        };

        var result = await _psychePipeline.ExecuteAsync(psycheRequest, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return VKResult.Failure<VKAgentAdditionalContext>(result.FirstError);
        }

        var response = result.Value;
        var systemParts = new List<string>();
        var contextMessages = new List<VKChatMessage>();

        foreach (var message in response.Messages)
        {
            if (message.Role == VKChatRole.System)
            {
                if (!string.IsNullOrWhiteSpace(message.Content))
                {
                    systemParts.Add(message.Content);
                }
            }
            else
            {
                contextMessages.Add(message);
            }
        }

        if (contextMessages.Count > 0
            && contextMessages[^1].Role == VKChatRole.User
            && string.Equals(contextMessages[^1].Content, request.Input, StringComparison.Ordinal))
        {
            contextMessages.RemoveAt(contextMessages.Count - 1);
        }

        var additional = new VKAgentAdditionalContext
        {
            SystemInstructionsAppendix = systemParts.Count > 0 ? string.Join("\n\n", systemParts) : null,
            ContextMessages = contextMessages
        };

        return VKResult.Success(additional);
    }

    private static VKSessionId ResolveSessionId(VKAgentContextRequest request)
    {
        if (request.Variables is not null
            && request.Variables.TryGetValue("SessionId", out var raw)
            && raw is not null
            && VKSessionId.TryParse(raw.ToString(), null, out var parsedFromVar))
        {
            return parsedFromVar;
        }

        if (!string.IsNullOrWhiteSpace(request.ThreadId)
            && VKSessionId.TryParse(request.ThreadId, null, out var parsedFromThread))
        {
            return parsedFromThread;
        }

        return VKSessionId.Empty;
    }

    private delegate bool TryParseId<T>(string input, out T value);

    private static T? ResolveTypedId<T>(
        IReadOnlyDictionary<string, object>? variables,
        string key,
        TryParseId<T> parser)
        where T : struct
    {
        if (variables is not null
            && variables.TryGetValue(key, out var raw)
            && raw is not null
            && parser(raw.ToString() ?? string.Empty, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}
