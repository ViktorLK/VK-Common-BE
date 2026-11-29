<manifest requires="CS.01, CS.03, CS.06, OR.03, AP.01, AP.02, AP.03, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.MEAI, OllamaSharp, Microsoft.Extensions.AI, Microsoft.Extensions.AI.Abstractions, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.MEAI.OpenAI, VK.Blocks.AI.MEAI.Google, OpenAI*, Azure*, Mscc.*, VK.Blocks.AI.Psyche, VK.Blocks.AI.Cortex, VK.Blocks.AI.Synapse">

# VK.Blocks AI.MEAI.Ollama Manifest

Thin vendor adapter sub-package implementing `IVKMEAIProviderAdapter` for Ollama (`ARCH-04`).

## 1. Ownership
- **Delegates**: OWN-MODEL-CALL → AI.MEAI, OWN-PROVIDER-TRANSLATION → AI.MEAI, OWN-TRANSPORT-RESILIENCE → AI.MEAI, OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI

## 2. Boundaries
- **Non-goals**: Execution middleware pipeline, failover orchestration, routing, token governance, and durable persistence (owned by `AI.MEAI`, `AI.Synapse`, or `Host`).
- Vendor SDK types (`OllamaSharp*`) MUST remain strictly internal behind `IVKMEAIProviderAdapter`.

## 3. Public Surface
- `VKAIMEAIOllamaBlock` marker (`Dependencies = [typeof(VKAIMEAIBlock)]`, `Toggleable = false`).
- `VKAIMEAIOllamaBuilderExtensions` (`AddOllama`) on `IVKAIMEAIBuilder`.

## 4. Defaults & Overrides
- Registers no adapters implicitly; host explicitly invokes `AddOllama()` on `IVKAIMEAIBuilder`.

## 5. Invariants
- **MEL-01** MUST route all outbound HTTP calls through the `AI.MEAI`-supplied resilient `HttpClient` without SDK-internal retries.
- **MEL-02** MUST translate `OllamaException` through `IVKMEAIProviderAdapter` without leaking `OllamaSharp` types past the internal boundary.

</manifest>
