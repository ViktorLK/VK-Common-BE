using System;
using System.Text.Json;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Materialization.Internal;

internal sealed class DefaultMaterializationBinder(IVKJsonSerializer jsonSerializer) : IVKMaterializationBinder // [AP.01]
{
    private readonly IVKJsonSerializer _jsonSerializer = VKGuard.NotNull(jsonSerializer);

    public string ExtractJsonBlock(string rawText)
    {
        return JsonBlockExtractor.ExtractJsonBlock(rawText);
    }

    public VKResult<T> Bind<T>(string rawJson, VKMaterializationToleranceMode toleranceMode = VKMaterializationToleranceMode.Strict) where T : class
    {
        VKGuard.NotNullOrWhiteSpace(rawJson);

        if (!TryPreparePayload(rawJson, toleranceMode, out var preparedJson, out var modeError))
        {
            return VKResult.Failure<T>(modeError);
        }

        try
        {
            // [CS.06] Use injected IVKJsonSerializer instead of raw JsonSerializer
            var result = _jsonSerializer.Deserialize<T>(preparedJson);
            if (result is null)
            {
                return VKResult.Failure<T>(VKAIEidosErrors.Binding.NullResult);
            }

            return VKResult.Success(result);
        }
        catch (JsonException ex)
        {
            return VKResult.Failure<T>(VKAIEidosErrors.Binding.JsonError(ex.Message));
        }
    }

    public VKResult<object> Bind(string rawJson, Type targetType, VKMaterializationToleranceMode toleranceMode = VKMaterializationToleranceMode.Strict)
    {
        VKGuard.NotNullOrWhiteSpace(rawJson);
        VKGuard.NotNull(targetType);

        if (!TryPreparePayload(rawJson, toleranceMode, out var preparedJson, out var modeError))
        {
            return VKResult.Failure<object>(modeError);
        }

        try
        {
            // [CS.06] Use injected IVKJsonSerializer instead of raw JsonSerializer
            var result = _jsonSerializer.Deserialize(preparedJson, targetType);
            if (result is null)
            {
                return VKResult.Failure<object>(VKAIEidosErrors.Binding.NullResult);
            }

            return VKResult.Success(result);
        }
        catch (JsonException ex)
        {
            return VKResult.Failure<object>(VKAIEidosErrors.Binding.JsonError(ex.Message));
        }
    }

    private string PreparePayload(string rawJson, VKMaterializationToleranceMode toleranceMode) =>
        toleranceMode == VKMaterializationToleranceMode.Lenient
            ? JsonBlockExtractor.RepairLocalJsonSyntax(rawJson)
            : ExtractJsonBlock(rawJson);

    private bool TryPreparePayload(
        string rawJson,
        VKMaterializationToleranceMode toleranceMode,
        out string preparedJson,
        out VKError error)
    {
        if (!Enum.IsDefined(toleranceMode))
        {
            preparedJson = string.Empty;
            error = VKAIEidosErrors.Binding.ToleranceModeNotSupported(toleranceMode);
            return false;
        }

        preparedJson = PreparePayload(rawJson, toleranceMode);
        if (string.IsNullOrWhiteSpace(preparedJson))
        {
            error = VKAIEidosErrors.Materialization.EmptyPayload;
            return false;
        }

        error = VKError.None;
        return true;
    }
}
