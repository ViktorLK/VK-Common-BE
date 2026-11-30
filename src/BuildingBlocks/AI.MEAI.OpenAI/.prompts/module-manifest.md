<manifest requires="CS.01, CS.03, CS.06, OR.03, AP.01, AP.02, AP.03, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.MEAI, OpenAI, Azure.AI.OpenAI, Microsoft.Extensions.AI.OpenAI, Microsoft.Extensions.AI, Microsoft.Extensions.AI.Abstractions, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.MEAI.Google, VK.Blocks.AI.MEAI.Ollama, OllamaSharp, Mscc.*, VK.Blocks.AI.Psyche, VK.Blocks.AI.Cortex, VK.Blocks.AI.Synapse">

# VK.Blocks AI.MEAI.OpenAI Manifest

Thin vendor adapter sub-package implementing `IVKMEAIProviderAdapter` for OpenAI, Azure OpenAI, and OpenAI-compatible wire endpoints (`ARCH-04`).

## 1. Ownership
- **Delegates**: OWN-MODEL-CALL → AI.MEAI, OWN-PROVIDER-TRANSLATION → AI.MEAI, OWN-TRANSPORT-RESILIENCE → AI.MEAI, OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI

## 2. Boundaries
- **Non-goals**: Execution middleware pipeline, failover orchestration, routing, token governance, and durable persistence (owned by `AI.MEAI`, `AI.Synapse`, or `Host`).
- Vendor SDK types (`OpenAI`, `Azure.AI.OpenAI`, `System.ClientModel`) MUST remain strictly internal behind `IVKMEAIProviderAdapter`.

## 3. Public Surface
- `VKAIMEAIOpenAIBlock` marker (`Dependencies = [typeof(VKAIMEAIBlock)]`, `Toggleable = false`).
- `VKAIMEAIOpenAIBuilderExtensions` (`AddOpenAI`, `AddAzureOpenAI`, `AddOpenAICompatible`) on `IVKAIMEAIBuilder`.

## 4. Defaults & Overrides
- Registers no adapters implicitly; host explicitly invokes `AddOpenAI()`, `AddAzureOpenAI()`, or `AddOpenAICompatible(...)` on `IVKAIMEAIBuilder`.

## 5. Invariants
- **MEO-01** MUST disable SDK-internal retries (`ClientRetryPolicy(maxRetries: 0)`) and route all outbound HTTP calls through the `AI.MEAI`-supplied resilient `HttpClient`.
- **MEO-02** MUST translate `ClientResultException` HTTP status codes, `Retry-After` headers, and `context_length_exceeded` errors through `IVKMEAIProviderAdapter` without leaking `System.ClientModel` types past the internal boundary.

</manifest>
