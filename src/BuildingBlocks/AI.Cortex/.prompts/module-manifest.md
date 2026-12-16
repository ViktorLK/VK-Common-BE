<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.05, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07, BB.08" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Psyche, VK.Blocks.Resilience, Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options, Microsoft.Extensions.DependencyInjection.Abstractions" forbidden="VK.Blocks.Workflow*, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, VK.Blocks.AI.Eidos, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.Cognitive, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Somatic, VK.Blocks.AI.Praxis, VK.Blocks.AI.Nexus, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks AI.Cortex Manifest

Single-turn dialogue production shell owning turn coordination, deadlines, idempotency, correlation, session lifecycle boundaries, cross-store erasure orchestration, single-turn afferent ingress & ambient perception, stateless fast semantic cognition, and efferent egress & output effects; delegates prompt assembly, model execution, structured contract parsing, connection health, long-term memory/knowledge, multi-step agents, affective state, and offline evaluation to owning modules.

## 1. Ownership
- **Owns**: OWN-TURN-ORCHESTRATION, OWN-TURN-TIME, OWN-SESSION-LIFECYCLE, OWN-TURN-IDEMPOTENCY, OWN-CORRELATION, OWN-CROSS-STORE-ERASURE, OWN-INTENT-CLASSIFY, OWN-ATTENTION-ARBITRATION, OWN-PRAGMATIC-APPRAISAL, OWN-INGRESS-NORMALIZE, OWN-INPUT-GUARD, OWN-EGRESS-GUARD, OWN-EGRESS-STREAM, OWN-OUTPUT-EFFECTS, OWN-EXPRESSION, OWN-DELIVERY-WATERMARK, OWN-INPUT-SIZE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-PROMPT-ASSEMBLY → AI.Psyche, OWN-PROMPT-BUDGET → AI.Psyche, OWN-OUTPUT-CONTRACT → AI.Eidos, OWN-OUTPUT-PARSE → AI.Eidos, OWN-STATIC-KNOWLEDGE → AI.Corpus, OWN-KNOWLEDGE-BUDGET → AI.Corpus, OWN-RECALL → AI.Engram, OWN-MEMORY-ERASURE → AI.Engram, OWN-AGENT-RUN → AI.AgentFramework, OWN-AGENT-WORKFLOW → AI.AgentFramework, OWN-ROUTE → AI.Synapse, OWN-CONN-HEALTH → AI.Synapse, OWN-MODEL-CALL → AI.MEAI, OWN-TENANT-ISOLATION → Host, OWN-CONTEXT-RESOLUTION → Host

## 2. Boundaries
- **Non-goals**: Multi-step autonomous planning or tool-execution loops (`AI.AgentFramework`), cross-process durable sagas (`VK.Blocks.Workflow`), offline quality evaluation (`AI.Probe`), durable affective/homeostatic/proactive state machines (`AI.Somatic` / `Host`), and provider-level circuit breakers (`AI.Synapse`).
- **Single-Turn Shell Scope**: Consolidates single-turn orchestration, afferent ingress/ambient perception, stateless fast cognition, and efferent egress/output effects via opt-in 3-tier hierarchical features (`Afferent` / `Cognition` / `Efferent`, `ADR-026`). The turn-orchestration coordinator itself stays algorithm-free (`ARCH-10`).
- **Pre-Turn Host Usability**: Fast semantic cognition MUST remain directly invocable by hosts before prompt assembly without requiring dialogue-pipeline execution, keeping domain-specific intent taxonomies in the host.

## 3. Public Surface
- Single-turn dialogue coordination, single-pass structured-output pipeline bridging, session lifecycle boundaries, leak-safe correlation scopes, and cross-store erasure orchestration.
- Afferent ingress normalization, tokenics, input guardrails, audio/sensor ingress, and client environment/situation ambient perception.
- Generic and default single-turn semantic intent triage, response gating, query rewriting, multi-source attention salience filtering, and pragmatic subtext appraisal.
- Efferent egress text/audio formatting, output guardrails, and output effects dispatching.
- Opt-in 3-tier hierarchical feature registration (`Afferent` / `Cognition` / `Efferent`) with domain-level master toggles, centralized relative stage scheduling, and per-call request overrides.

## 4. Defaults & Overrides
- Co-locates neutral heuristic/pass-through fallbacks, in-process correlation scopes, and session-boundary evaluators; cost- or modality-heavy slices opt in explicitly rather than registering by default.
- Hosts supply durable turn-idempotency stores, session-ended handlers, erasure adapters, and explicit service overrides via builder or DI replacement.

## 5. Invariants
### Turn Coordination & Lifecycle
- **CTX-01** MUST keep turn coordination free of domain algorithms, runtime reflection, and ad-hoc JSON parsing, bridging structured output strictly in a single pass via the shared AI structured-output seam.
- **CTX-02** MUST enforce turn deadlines solely through cancellation propagation and MUST NEVER retry an entire turn or hold provider-level circuit breakers (reason: prevents duplicate side effects, double billing, and cross-provider blackouts).
- **CTX-03** MUST establish trace, turn, and session-affinity correlation at turn entry with leak-safe scope restoration.
- **CTX-04** MUST enforce turn-level persistence and side-effect idempotency keyed by turn identity, distinct from per-model-call idempotency.
- **CTX-05** MUST NOT implement multi-turn agent loops or cross-turn durable sagas.
- **CTX-06** MUST evaluate session-expiration boundaries deterministically and isolate non-fatal subscriber failures so completed turn outputs remain intact.
- **CTX-07** MUST orchestrate cross-store erasure idempotently across memory, history, and host-owned audit stores, surfacing partial failures as typed errors for safe replay.

### Fast Semantic Cognition
- **CTX-08** MUST keep semantic triage, attention arbitration, and pragmatic appraisal stateless with zero durable persistence; outputs are advisory signals and never direct mutations of relationship, memory, or persona state.
- **CTX-09** MUST enforce per-call SLA timeouts with graceful degradation on cognitive calls without holding connection circuit-breaker state or re-invoking the main generation model.
- **CTX-10** MUST separate semantic salience filtering from mechanical token-budget truncation, never dropping mandatory constitutional or safety instructions, skipping side effects and redundant re-execution in weave-only, sandbox, or pre-resolved turns, and excluding raw user input from logs and metrics.

</manifest>
