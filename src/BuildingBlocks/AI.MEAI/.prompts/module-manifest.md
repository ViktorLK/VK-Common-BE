<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, OR.03, AP.01, AP.02, AP.04, AP.05, AP.06, BB.02, BB.05, BB.06, BB.07, BB.08" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.Resilience, Microsoft.Extensions.AI, Microsoft.Extensions.AI.Abstractions, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Http, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options, Microsoft.ML.Tokenizers" forbidden="VK.Blocks.AI.Psyche, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.Eidos, VK.Blocks.AI.AgentFramework, VK.Blocks.AI.Cortex, VK.Blocks.AI.Synapse, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, Microsoft.Agents.AI*, Microsoft.SemanticKernel*, Microsoft.Extensions.AI.OpenAI, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.MEAI Manifest

Implements the `VK.Blocks.AI` execution ports over `Microsoft.Extensions.AI` (MEAI) as the stateless execution data plane and vendor-neutral pipeline for a single logical model call; delegates contracts, routing/health/quota/cost governance, durable persistence, and concrete vendor SDK wire adapters to owning modules.

## 1. Ownership
- **Owns**: OWN-MODEL-CALL, OWN-PROVIDER-TRANSLATION, OWN-TRANSPORT-RESILIENCE, OWN-FAILOVER-EXECUTION, OWN-USAGE-ACTUAL, OWN-CALL-IDEMPOTENCY, OWN-TOOL-LOOP, OWN-TOOL-FILTER, OWN-OUTBOUND-GUARD, OWN-REQUEST-CAP
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-CATALOG → AI, OWN-TOOL-CONTRACT → AI, OWN-TOKEN-COUNT → AI, OWN-ROUTE → AI.Synapse, OWN-CONN-HEALTH → AI.Synapse, OWN-PROVIDER-CAPACITY → AI.Synapse, OWN-QUOTA → AI.Synapse, OWN-CUMULATIVE-QUOTA → AI.Synapse, OWN-COST → AI.Synapse, OWN-CREDENTIAL-REF → AI.Synapse, OWN-AUDIT-PERSISTENCE → Host, OWN-SECRET-STORE → Host

## 2. Boundaries
- **Non-goals**: Conversation/prompt assembly (`AI.Psyche`), memory (`AI.Engram`), knowledge (`AI.Corpus`), output contract negotiation/repair (`AI.Eidos`), multi-step agent loops (`AI.AgentFramework`), turn deadlines (`AI.Cortex`), circuit-breaker state/rate-limiting/quota/pricing (`AI.Synapse`), durable audit/secret persistence (`Host`), and vendor-specific SDK wire dependencies (`AI.MEAI.{OpenAI|Google|Ollama}`).
- **Package Split Architecture**: `AI.MEAI` owns the vendor-neutral execution pipeline, governance middlewares, failover loop, and tokenizer integration; concrete vendor wire adapters (`OpenAI`/`AzureOpenAI`/OpenAI-compatible, `Google`, `Ollama`) live in isolated thin `AI.MEAI.{OpenAI|Google|Ollama}` sub-packages (`ARCH-04`) registered through `IVKMEAIProviderAdapter`.
- Provider-specific schema and tool translation lives exclusively in the vendor sub-packages (`Excludes: AI.Eidos`), strictly sealed behind `internal` boundaries.

## 3. Public Surface
- Stateless `Provided`-tier implementations of `VK.Blocks.AI` chat, text, embedding, audio, and image ports, plus `Tiktoken`-backed token counting.
- Keyed and default `MEAI` client registrations for downstream consumers (`AI.AgentFramework`) with zero vendor SDK or `MEAI` type leakage on `VK.Blocks.AI` contracts.
- Public provider-adapter extension seam (`IVKMEAIProviderAdapter` and `AddProviderAdapter` builder extensions) for modular registration of isolated vendor wire adapters.
- Capability slices (`Chat`, `Text`, `Embeddings`, `Audio`, `ImageGeneration`, `Governance`, `AtomicTools`) with typed options and explicit override builders.

## 4. Defaults & Overrides
- Replaces `VK.Blocks.AI` `NoOp`/`Fallback` engines and approximate token counter at the `Provided` tier without registration-order sensitivity.
- Falls back to `VK.Blocks.AI` `NoOp` routing, observation, credential-resolution, and guardrail detector contracts when `AI.Synapse` or custom `Host` implementations are not registered.

## 5. Invariants
- **MEA-01** MUST remain stateless across calls; the only permitted loop is single-call tool invocation (`OWN-TOOL-LOOP`), which MUST be bypassed via a single-ownership gate (`vk.autoInvokeTools = false`) when an upstream runtime (`AI.AgentFramework`) owns tool looping.
- **MEA-02** MUST resolve providers explicitly through the provider-adapter seam (`IVKMEAIProviderAdapter`) without reflection or concrete SDK fallbacks, fail when a selected provider is unregistered, and resolve dynamic candidate `CredentialRef` secrets via `IVKAICredentialResolver` without caching plaintext in enumerable state.
- **MEA-03** MUST enforce a fixed onion order per modality — Chat: `OTel/Audit` → `Idempotency` → `FunctionInvocationGate` → `OutboundGuard & RequestCap` → `Routing/Failover` → `Transport`; Embeddings/Audio/Image apply their modality-applicable subset in the same relative order (toggleable only, never reordered).
- **MEA-04** MUST execute `OWN-OUTBOUND-GUARD` fail-closed (injection check before immutable PII masking while preserving non-text `DataContent`/`UriContent`/`ToolCall` payloads) and enforce `OWN-REQUEST-CAP` as a hard pre-call ceiling without silent truncation or parallel rate limiting.
- **MEA-05** MUST ensure `OWN-TOOL-FILTER` is the single execution point for tool filtering, result truncation, and fail-closed approval across direct calls and agent runtimes, and scope `OWN-CALL-IDEMPOTENCY` to the logical model call rather than individual tool-loop iterations.
- **MEA-06** MUST route all outbound HTTP traffic through `VK.Blocks.Resilience` named transport policies (exponential backoff + jitter retry, per-attempt timeout) with vendor SDK internal retries disabled, and MUST NOT hold circuit-breaker state (`OWN-CONN-HEALTH` belongs to `AI.Synapse`).
- **MEA-07** MUST propagate pre-call token estimates to `AI.Synapse`, honor control-plane rejections (`QuotaExceeded`, `RateLimitExceeded`, `CapabilityMismatchOnDowngrade`, security errors) by failing immediately with `RetryAfterMs` metadata (never silently falling back to a default client), and halt `OWN-FAILOVER-EXECUTION` immediately upon `FirstChunkCommitted`, `HasToolSideEffects`, `OutcomeUnknown`, terminal 4xx rejection, or `MaxTotalAttempts` exhaustion.
- **MEA-08** MUST deterministically release `IVKAICapacityLease` and report `OWN-USAGE-ACTUAL` (derived strictly from provider responses) plus terminal failure/interruption classification to `IVKAIInvocationObserver` across normal completion, fault, cancellation, and mid-stream disposal.
- **MEA-09** MUST derive `ActivitySource`/`Meter` from the block identifier, keep metric tags low-cardinality, and exclude raw prompts and completions from telemetry by default.

</manifest>
