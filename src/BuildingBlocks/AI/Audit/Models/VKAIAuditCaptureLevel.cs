namespace VK.Blocks.AI;

/// <summary>
/// Controls the capture depth of AI audit records.
/// </summary>
public enum VKAIAuditCaptureLevel : byte
{
    /// <summary>
    /// Captures metadata only (default; excludes raw request and response payloads).
    /// </summary>
    Metadata = 0,

    /// <summary>
    /// Captures metadata plus one-way redacted request and response payloads.
    /// </summary>
    Redacted = 1,

    /// <summary>
    /// Captures metadata plus full raw request and response payloads (explicit opt-in).
    /// </summary>
    Full = 2
}
