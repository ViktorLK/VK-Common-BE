using System;

namespace VK.Blocks.Observability;

public sealed class VKApplicationEnricher(VKObservabilityOptions options) : IVKLogEnricher
{
    public void Enrich(Action<string, object?> propertyAdder)
    {
        propertyAdder("service.name", options.ApplicationName);
        propertyAdder("service.version", options.ServiceVersion);
        propertyAdder("deployment.environment", options.Environment);
    }
}
