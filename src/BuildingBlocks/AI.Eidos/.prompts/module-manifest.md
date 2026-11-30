<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.05, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07" allowed="VK.Blocks.Core, VK.Blocks.AI, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.Psyche*, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, VK.Blocks.AI.Cortex, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks AI.Eidos Manifest

Pure zero-I/O, zero-Psyche, zero-vendor-SDK capability block governing response contracts, static capability negotiation with provider-neutral projection, and deterministic local extraction, schema validation, syntax repair, and strongly-typed DTO binding; delegates prompt assembly, vendor wire schema translation, model execution/retries, circuit-breaker health, domain effect dispatch, and durable persistence to owning modules.

## 1. Ownership
- **Owns**: OWN-OUTPUT-CONTRACT, OWN-OUTPUT-NEGOTIATION, OWN-OUTPUT-PARSE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-CATALOG → AI, OWN-PROVIDER-TRANSLATION → AI.MEAI, OWN-MODEL-CALL → AI.MEAI, OWN-TRANSPORT-RESILIENCE → AI.MEAI, OWN-CONN-HEALTH → AI.Synapse, OWN-OUTPUT-EFFECTS → AI.Efferent, OWN-AUDIT-PERSISTENCE → Host

## 2. Boundaries
- **Non-goals**: Prompt text/message assembly (`AI.Psyche`), vendor-specific JSON Schema or tool translation (`AI.MEAI.{OpenAI|Google|Ollama}`), implicit LLM re-invocation loops (`AI.MEAI` / `AI.Cortex`), circuit-breaker state (`AI.Synapse`), domain event/effect dispatching (`AI.Efferent`), and durable contract registry or audit persistence (`Host`).
- **Standalone Capability**: `AI.Eidos` depends exclusively on `VK.Blocks.Core` and `VK.Blocks.AI` so both dialogue pipelines (`AI.Cortex` / `AI.Psyche`) and non-dialogue offline or background consumers (`AI.Engram`, `AI.Corpus`, `AI.Afferent`) consume structured output governance without pulling in conversation state.

## 3. Public Surface
- Contract and schema factory, logical/versioned resolver, fluent dynamic schema builder, and offline schema migration/evolution analyzers (`IVKSchemaFactory`, `IVKSchemaResolver`, `VKDynamicSchemaBuilder`, `IVKSchemaMigrator`, `IVKSchemaEvolutionAnalyzer`).
- Static three-state capability detector, contract negotiator, and provider-neutral contract projector (`IVKProviderCapabilityDetector`, `IVKContractNegotiator`, `IVKContractProjector`).
- Deterministic local JSON extractor, schema validator, typed binder, advisory corrective-prompt repair/retry policy, and provisional streaming parser (`IVKMaterializationValidator`, `IVKMaterializationBinder`, `IVKMaterializationRepairService`, `IVKMaterializationRetryPolicy`, `IVKStreamingParser`).
- Standalone cross-slice coordinator (`IVKOutputContractOrchestrator`), `VK.Blocks.AI` seam adapter (`EidosStructuredOutputProcessor` implementing `IVKStructuredOutputProcessor`), and per-turn request arguments (`VKAIEidosRequestArgs`).

## 4. Defaults & Overrides
- Co-locates bounded in-memory schema caches and contract registries, catalog-backed three-state capability detection, deterministic local syntax repair, and strict/lenient DTO binders registered idempotently via `TryAdd`.
- Replaces `VK.Blocks.AI`'s fallback `NoOpStructuredOutputProcessor` deterministically at the `Provided` tier (`IVKStructuredOutputProcessor`), while preserving any explicit `Host` custom registration regardless of registration order (`ARCH-05`).
- `Host` overrides contract registries, capability overrides, validators, or schema migrators deterministically via standard DI registrations without registration-order sensitivity.

## 5. Invariants
- **EID-01** MUST remain completely decoupled from `AI.Psyche`, third-party AI/vendor SDKs, HTTP transports, and persistence engines.
- **EID-02** MUST project contracts solely into provider-neutral representations (`Excludes: OWN-PROVIDER-TRANSLATION`); vendor-specific JSON Schema transformations belong exclusively to `AI.MEAI.{OpenAI|Google|Ollama}`.
- **EID-03** MUST evaluate model capabilities through `IVKAIModelCatalog` three-state facts (`Supported` / `Unsupported` / `Unknown`) and explicit overrides (`AIB-04`); model-name substring/prefix heuristics are prohibited and `Unknown` MUST NOT be silently treated as `Unsupported`.
- **EID-04** MUST keep extraction, local syntax repair, schema validation, and DTO binding purely local and deterministic; MUST NEVER implicitly re-invoke LLM calls or hold circuit-breaker state (`Resilience Layering`), returning advisory recovery decisions to the caller instead.
- **EID-05** MUST validate output against the contract schema before DTO binding and surface empty or invalid payloads as explicit typed `VKResult` failures using centralized `VKAIEidosErrors` constants — never swallowing failures as `VKResult.Success` with null models.
- **EID-06** MUST treat streaming partial output as provisional until full payload validation and binding succeed.
- **EID-07** MUST separate logical contract identity (`ContractName`) from `Version` and keep schema migration and compatibility analysis strictly offline off per-turn hot paths.
- **EID-08** MUST bound all in-memory schema caches and contract registries (`DNA-05`), avoid shared mutable reflection state across threads, and measure durations solely via injected `TimeProvider` (`CS.06`).
- **EID-09** MUST emit telemetry and logs solely through `[VKBlockDiagnostics<VKAIEidosBlock>]` and `[LoggerMessage]` with low-cardinality tags (`OR.01`), excluding raw LLM response payloads from logs and metrics by default (`AIB-08`).

</manifest>
