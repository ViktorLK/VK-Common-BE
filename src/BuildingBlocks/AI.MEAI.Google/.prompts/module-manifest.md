<manifest requires="CS.01, CS.03, CS.06, OR.03, AP.01, AP.02, AP.03, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.MEAI, Mscc.GenerativeAI, Mscc.GenerativeAI.Microsoft, Microsoft.Extensions.AI, Microsoft.Extensions.AI.Abstractions, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.MEAI.OpenAI, VK.Blocks.AI.MEAI.Ollama, OpenAI*, Azure*, OllamaSharp, VK.Blocks.AI.Psyche, VK.Blocks.AI.Cortex, VK.Blocks.AI.Synapse">

# VK.Blocks AI.MEAI.Google Manifest

Thin vendor adapter sub-package implementing `IVKMEAIProviderAdapter` for Google Gemini (`ARCH-04`).

## 1. Ownership
- **Delegates**: OWN-MODEL-CALL → AI.MEAI, OWN-PROVIDER-TRANSLATION → AI.MEAI, OWN-TRANSPORT-RESILIENCE → AI.MEAI, OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI

## 2. Boundaries
- **Non-goals**: Execution middleware pipeline, failover orchestration, routing, token governance, and durable persistence (owned by `AI.MEAI`, `AI.Synapse`, or `Host`).
- Vendor SDK types (`Mscc.GenerativeAI*`) MUST remain strictly internal behind `IVKMEAIProviderAdapter`.

## 3. Public Surface
- `VKAIMEAIGoogleBlock` marker (`Dependencies = [typeof(VKAIMEAIBlock)]`, `Toggleable = false`).
- `VKAIMEAIGoogleBuilderExtensions` (`AddGoogle`) on `IVKAIMEAIBuilder`.

## 4. Defaults & Overrides
- Registers no adapters implicitly; host explicitly invokes `AddGoogle()` on `IVKAIMEAIBuilder`.

## 5. Invariants
- **MEG-01** MUST disable `Mscc.GenerativeAI` SDK-internal retries (`Retry.Maximum = 1`, `RetryStatusCodes = []`) via `GoogleRoutingChatClient` (unconditionally overriding caller-supplied retry keys) and route all outbound HTTP calls (including `GoogleEmbeddingGenerator` REST calls) through the `AI.MEAI`-supplied resilient `HttpClient`.
- **MEG-02** MUST translate `GeminiApiTimeoutException` and `GeminiApiException` HTTP status codes and `Retry-After` headers through `IVKMEAIProviderAdapter` without leaking `Mscc.GenerativeAI` types past the internal boundary.

</manifest>
