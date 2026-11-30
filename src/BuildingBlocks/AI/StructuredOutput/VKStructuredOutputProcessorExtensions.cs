using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Typed convenience extensions for <see cref="IVKStructuredOutputProcessor"/>.
/// Follows [AP.03].
/// </summary>
public static class VKStructuredOutputProcessorExtensions
{
    /// <summary>
    /// Completes structured output materialization and casts the resulting model to <typeparamref name="T"/>.
    /// </summary>
    public static VKResult<T> CompleteAs<T>(
        this IVKStructuredOutputProcessor processor,
        string rawResponse,
        VKStructuredOutputPreparation preparation) where T : class
    {
        VKGuard.NotNull(processor);
        VKGuard.NotNull(preparation);

        var result = processor.Complete(rawResponse, preparation);
        if (result.IsFailure)
        {
            return VKResult.Failure<T>(result.Errors);
        }

        if (result.Value.Envelope.RawModel is T typedModel)
        {
            return VKResult.Success(typedModel);
        }

        return VKResult.Failure<T>(
            VKAIErrors.StructuredDeserializationFailed($"Structured output model could not be bound to '{typeof(T).Name}'."));
    }
}
