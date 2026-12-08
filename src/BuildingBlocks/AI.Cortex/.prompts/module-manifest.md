<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Psyche, VK.Blocks.Resilience, Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options, Microsoft.Extensions.DependencyInjection.Abstractions" forbidden="VK.Blocks.Workflow*, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, VK.Blocks.AI.Eidos, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks AI.Cortex Manifest

Thin top-level coordinator for single-turn cognitive orchestration, turn deadlines, correlation propagation, session lifecycle boundaries, and cross-store compliance erasure; holds zero domain algorithms, zero prompt assembly, zero output parsing, and zero transport retries or circuit breakers.

## 1. Ownership
- **Owns**: OWN-TURN-ORCHESTRATION, OWN-TURN-TIME, OWN-SESSION-LIFECYCLE, OWN-TURN-IDEMPOTENCY, OWN-CORRELATION, OWN-CROSS-STORE-ERASURE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-PROMPT-ASSEMBLY → AI.Psyche, OWN-OUTPUT-PARSE → AI.Eidos, OWN-INGRESS-NORMALIZE → AI.Afferent, OWN-EGRESS-STREAM → AI.Efferent, OWN-MEMORY-ERASURE → AI.Engram, OWN-AGENT-RUN → AI.AgentFramework, OWN-AGENT-WORKFLOW → AI.AgentFramework, OWN-ROUTE → AI.Synapse, OWN-MODEL-CALL → AI.MEAI, OWN-TENANT-ISOLATION → Host, OWN-CONTEXT-RESOLUTION → Host

## 2. Boundaries
- **Single-Turn Coordinator Only**: Coordinates a **single cognitive turn** (`OWN-TURN-ORCHESTRATION`), session boundary lifecycle (`OWN-SESSION-LIFECYCLE`), and cross-store compliance erasure (`OWN-CROSS-STORE-ERASURE`). Multi-step in-process agent loops belong to `AI.AgentFramework`, and cross-turn durable step-ledger workflows belong directly to `VK.Blocks.Workflow` (legacy Cortex `LoopOrchestration` and `Workflow.Abstractions` reference are retired and scheduled for removal).
- **Orchestration Purity (`ARCH-10`)**: Receives pre-resolved business/persona context from `Host` (`OWN-CONTEXT-RESOLUTION`); never resolves tenant permissions, never assembles prompts, never performs regex JSON extraction or reflective DTO sniffing (`OWN-OUTPUT-PARSE` belongs strictly to `AI.Eidos`), and never executes retries or holds circuit breakers. Hosts a thin, single-pass `Psyche` pipeline bridge (`StructuredOutputPrepareStage` + `StructuredOutputMaterializeMiddleware`) consuming `VK.Blocks.AI`'s `IVKStructuredOutputProcessor` seam without referencing `AI.Eidos`.
- **Structured Output Bridge Scope**: Cortex's `Psyche` bridge is the default producer of `VKAIConstants.StructuredModelMetadataKey` and natural-language projection for downstream stages (`AI.Efferent.OutputEffects`, `AI.Psyche.EchoSave`). Hosts driving `IVKPsychePipeline` directly without `AI.Cortex` must invoke `IVKStructuredOutputProcessor` explicitly. `ProcessTurnAsync<TDto>` enforces the same 3-tier fail-closed control (`VKTurnOrchestrationOptions.EnableStructuredOutput` and `IVKStructuredOutputProcessor.IsConfigured`).

## 3. Public Surface
- Single-turn cognitive coordinator (`IVKChatTurnOrchestrator`) and turn request/result contracts (`VKChatTurnRequest`, `VKChatTurnResult`).
- Session expiration evaluator and post-session consolidation coordinator (`IVKSessionLifecycleCoordinator`, `IVKSessionEndedHandler`).
- Leak-safe correlation scope accessor and context contracts (`IVKCortexCorrelationAccessor`, `VKCortexCorrelationContext`).
- Cross-store compliance erasure coordinator contract and `Psyche` → `IVKAgentContextProvider` bridge registration.

## 4. Defaults & Overrides
- Ships default single-turn coordinator, `AsyncLocal`-backed correlation scope accessor, and idle/day-boundary session coordinator via feature slices (`TurnOrchestration`, `SessionLifecycle`, `CorrelationContext`).
- `Host` supplies durable turn-idempotency stores, session-ended consolidation handlers, and host-owned store erasure adapters via ports.

## 5. Invariants
- **CTX-01** MUST remain a pure coordinator with zero domain algorithms, zero runtime reflection, and zero ad-hoc JSON fence parsing; structured DTO binding MUST rely strictly on typed contracts populated by `AI.Eidos` or `VK.Blocks.AI` structured ports.
- **CTX-02** MUST enforce `OWN-TURN-TIME` solely as a total turn deadline propagated via `CancellationToken` (`Resilience` total-timeout pipeline) and MUST NEVER retry a turn or maintain a turn-level circuit breaker (preventing duplicate tool side effects, double billing, and cross-provider blackout).
- **CTX-03** MUST establish `TraceId`, deterministic `TurnId`, and default `AffinityKey` at turn entry (`OWN-CORRELATION`) using leak-safe scope restoration so all model calls within the turn share session affinity in `AI.Synapse` and correlation in telemetry.
- **CTX-04** MUST enforce `OWN-TURN-IDEMPOTENCY` at the turn persistence/side-effect boundary keyed by `TurnId`, distinct from `AI.MEAI`'s per-model-call idempotency (`OWN-CALL-IDEMPOTENCY`).
- **CTX-05** MUST NOT implement multi-turn agent loops; multi-step autonomous execution delegates to `AI.AgentFramework` and durable cross-turn sagas compose `IVKChatTurnOrchestrator` as an atomic step inside `VK.Blocks.Workflow`.
- **CTX-06** MUST evaluate `OWN-SESSION-LIFECYCLE` boundaries deterministically via injected `TimeProvider` and isolate non-fatal failures in individual `IVKSessionEndedHandler` subscribers so completed turn responses remain intact.
- **CTX-07** MUST orchestrate `OWN-CROSS-STORE-ERASURE` idempotently across memory (`AI.Engram`), conversation history (`AI.Psyche`/`Host`), and audit stores, surfacing partial failures as structured `VKResult` errors for safe replay.

</manifest>
