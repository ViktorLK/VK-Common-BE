using System;
using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

public sealed record VKSystemEvent(
    DateTimeOffset Timestamp,
    string Category,
    string EventName,
    IReadOnlyDictionary<string, object> Payload
);
