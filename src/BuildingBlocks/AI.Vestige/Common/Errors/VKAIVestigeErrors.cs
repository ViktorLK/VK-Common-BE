using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Standardized error constants for <c>VK.Blocks.AI.Vestige</c> ([CS.01], [FS-02]).
/// </summary>
public static class VKAIVestigeErrors
{
    public static readonly VKError QueueFull = VKError.Failure(
        "AI.Vestige.Capture.QueueFull",
        "The bounded audit capture queue is full and the record was dropped.");

    public static readonly VKError WriteFailed = VKError.Failure(
        "AI.Vestige.Capture.WriteFailed",
        "Failed to persist an audit batch to the configured audit writer.");

    public static readonly VKError RedactionTimeout = VKError.Failure(
        "AI.Vestige.Redaction.Timeout",
        "Audit payload redaction exceeded the configured execution timeout.");

    public static readonly VKError RedactionFailed = VKError.Failure(
        "AI.Vestige.Redaction.Failed",
        "Audit payload redaction failed; raw payload was discarded for safety.");

    public static readonly VKError KeyNotFound = VKError.NotFound(
        "AI.Vestige.Erasure.KeyNotFound",
        "No subject encryption key was found for the requested erasure scope.");

    public static readonly VKError ErasurePartialFailure = VKError.Failure(
        "AI.Vestige.Erasure.PartialFailure",
        "One or more backing stores failed during audit erasure; safe to retry.");

    public static readonly VKError IntegrityChainBroken = VKError.Failure(
        "AI.Vestige.Integrity.ChainBroken",
        "Audit integrity hash chain verification detected a mismatch.");

    public static readonly VKError InvalidCursor = VKError.Validation(
        "AI.Vestige.Query.InvalidCursor",
        "The supplied keyset pagination cursor is malformed or invalid.");

    public static readonly VKError PayloadNotFound = VKError.NotFound(
        "AI.Vestige.Query.PayloadNotFound",
        "No audit payload was found for the requested tenant and audit ID.");
}
