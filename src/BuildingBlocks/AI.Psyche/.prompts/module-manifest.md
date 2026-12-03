<manifest requires="CS.01, CS.03, CS.04, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.05, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07" allowed="VK.Blocks.Core, VK.Blocks.AI, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.Psyche.EFCore, VK.Blocks.AI.Cortex, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Eidos, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, Microsoft.EntityFrameworkCore*, StackExchange.Redis*, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.Psyche Manifest

Minimal runnable dialogue prompt orchestration runtime owning prompt assembly, prompt-window history pruning, prompt budget enforcement, short-term history (`Echo`) and session thread (`Session`) domain models/ports, persona/directive/pattern/profile models/ports, and zero-vector-DB keyword/rule knowledge matching; delegates model execution, durable persistence, business context resolution, session-boundary lifecycle fan-out, enterprise RAG, and long-term memory to owning modules.

## 1. Ownership
- **Owns**: OWN-PROMPT-ASSEMBLY, OWN-PROMPT-HISTORY, OWN-PROMPT-BUDGET, OWN-HISTORY-MODEL, OWN-SESSION-MODEL, OWN-PERSONA-DIRECTIVE, OWN-KEYWORD-KNOWLEDGE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-CATALOG → AI, OWN-TOKEN-COUNT → AI, OWN-MODEL-CALL → AI.MEAI, OWN-HISTORY-PERSIST → Host, OWN-CONTEXT-RESOLUTION → Host, OWN-SESSION-LIFECYCLE → AI.Cortex, OWN-STATIC-KNOWLEDGE → AI.Corpus, OWN-RECALL → AI.Engram, OWN-RUN-CONTEXT-REDUCTION → AI.AgentFramework, OWN-MEMORY-COMPRESSION → AI.Engram

## 2. Boundaries
- **Non-goals**: Concrete LLM invocation and provider translation (`AI.MEAI`), durable EF Core / SQL / Redis persistence (`AI.Psyche.EFCore` / `Host`), business permission/default resolution (`Host`), cross-module session-end fan-out (`AI.Cortex`), vector RAG and approval governance (`AI.Corpus`), long-term derived memory and L1-L3 compression (`AI.Engram`), and agent-run context reduction (`AI.AgentFramework`).
- **Extensible Pipeline Core**: Executes deterministic parallel-group Before/After stages, Onion middlewares, and Weaving tasks via `VK.Blocks.AI` ports (`IVKChatEngine`, `IVKTokenCounter`, `IVKAIModelCatalog`) without referencing downstream extensions or concrete ORM adapters.

## 3. Public Surface
- Pipeline orchestration contracts (`IVKPsychePipeline`, `IVKPsychePipelineStage`, `IVKPsycheMiddleware`, `IVKWeavingPipelineTask`, `VKPsycheContext`, `VKPsycheRequest`, `VKPsycheResponse`) and `VKPsychePipelineScheduler` stage ordering registry.
- Domain models, typed IDs, renderers, and repository/store ports for `Echo` (`IVKEchoStore`, `VKEchoTrace`, `VKEchoMetadata`), `Session` (`IVKPsycheSessionRepository`, `VKSessionThread`), `Persona`, `Directive`, `Pattern`, `Profile`, and zero-vector-DB `Knowledge` (`IVKPsycheKnowledgeRepository`, `VKKnowledgeEntry`).
- Deterministic factory (`IVKPsycheModelFactory`), token evaluator (`IVKPsycheTokenEvaluator`), XML prompt builder (`VKPromptXmlBuilder`), and hierarchical feature/request-args options (`VKAIPsycheOptions`, `VKEchoOptions`, `VKWeavingOptions`, `VKKnowledgeOptions`, `VKSessionOptions`, `VKPersonaOptions`, `VKDirectiveOptions`, `VKPatternOptions`, `VKProfileOptions`, `VKPipelineOptions`).

## 4. Defaults & Overrides
- Co-locates bounded `InMemory` defaults for `Echo`, `Session`, `Persona`, `Directive`, `Pattern`, `Profile`, and `Knowledge` registered idempotently via `TryAdd` (`ARCH-05`, `AP.02`).
- `AI.Psyche.EFCore` (optional official preset) or `Host` implementations replace default stores deterministically via DI without registration-order sensitivity. Domain aggregate `Rehydrate(...)` factories remain `internal` to protect domain invariants, with compile-time `InternalsVisibleTo` granted solely to the sibling official persistence adapter `VK.Blocks.AI.Psyche.EFCore`.

## 5. Invariants
- **PSY-01** MUST remain 100% free of ORM packages, vendor AI SDKs, and peer AI BuildingBlock references (`ARCH-01`), keeping `Rehydrate(...)` factories `internal` (`ARCH-07`) with `InternalsVisibleTo` restricted strictly to `VK.Blocks.AI.Psyche.EFCore` (never creating a reverse project dependency).
- **PSY-02** MUST execute parallel-group pipeline stages and prompt weaving deterministically using thread-safe immutable segment/echo containers (`OWN-PROMPT-ASSEMBLY`).
- **PSY-03** MUST enforce `OWN-PROMPT-BUDGET` using `IVKTokenCounter` and `IVKAIModelCatalog` (`ContextWindowSize`), failing closed with typed `VKResult` errors when fixed non-history segments plus `MinRetainedTurns` exceed the available prompt budget.
- **PSY-04** MUST scope `OWN-PROMPT-HISTORY` strictly to single-prompt window selection (distinct from `OWN-RUN-CONTEXT-REDUCTION` and `OWN-MEMORY-COMPRESSION`), supporting two-phase metadata retrieval, `Continuous` ancestry tracing, and `Fork` cutoffs while skipping persistence under `WeaveOnly` or `IsSandbox`.
- **PSY-05** MUST require `IVKEchoStore` (`OWN-HISTORY-MODEL`) to support idempotent session-level physical erasure (`DeleteBySessionAsync`) for `OWN-CROSS-STORE-ERASURE`.
- **PSY-06** MUST keep `OWN-KEYWORD-KNOWLEDGE` free of vector store dependencies, enforce strict regex match timeouts (`<= 100ms`), and bound compiled matcher caches.
- **PSY-07** MUST bound all default in-memory stores and caches (`DNA-05`) and register all block/feature services idempotently via `TryAdd` (`ARCH-05`, `AP.02`).
- **PSY-08** MUST obtain all timestamps, durations, and identifiers via injected `TimeProvider` and `IVKGuidGenerator` (`CS.06`, `DNA-01`); direct `Stopwatch.StartNew()` wall-clock timing is prohibited.
- **PSY-09** MUST emit all logs and metrics via `[VKBlockDiagnostics<VKAIPsycheBlock>]` and `[LoggerMessage]` (`OR.01`), excluding raw prompt/message text from logs and high-cardinality tags from metrics (`AIB-08`).

</manifest>
