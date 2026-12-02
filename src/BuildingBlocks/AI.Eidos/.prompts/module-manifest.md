<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.05, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07" allowed="VK.Blocks.Core, VK.Blocks.AI, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.Psyche*, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, VK.Blocks.AI.Cortex, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks AI.Eidos Manifest

Pure zero-I/O capability block governing response contracts, explicit-opt-in mode negotiation with provider-neutral projection, and deterministic local extraction, schema validation, and typed binding; delegates prompt assembly, vendor schema translation, model execution, health state, domain effects, and persistence to owning modules.

## 1. Ownership
- **Owns**: OWN-OUTPUT-CONTRACT, OWN-OUTPUT-NEGOTIATION, OWN-OUTPUT-PARSE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-CATALOG → AI, OWN-PROVIDER-TRANSLATION → AI.MEAI, OWN-MODEL-CALL → AI.MEAI, OWN-TRANSPORT-RESILIENCE → AI.MEAI, OWN-CONN-HEALTH → AI.Synapse, OWN-OUTPUT-EFFECTS → AI.Efferent, OWN-AUDIT-PERSISTENCE → Host

## 2. Boundaries
- **Non-goals**: Implicit model re-invocation or repair loops (reconsider only if a dedicated orchestration layer outside per-turn pipelines requires closed-loop retries), and automatic silent degradation to prompt-based JSON mode (reconsider only if an ecosystem-wide fallback policy is adopted).
- **Dialogue Independence**: Usable by non-dialogue offline and background consumers without pulling in conversation state or prompt-assembly lifecycles.

## 3. Public Surface
- Static-type, polymorphic-union, and dynamic schema construction, plus logical/versioned contract resolution.
- Three-state capability evaluation, explicit-opt-in mode negotiation, and separated provider-neutral projection strategies for native structured output and optional prompt-based JSON.
- Deterministic local payload extraction, optional lenient syntax repair, pre-binding schema validation, typed object binding, and provisional incremental streaming parsing.
- Cross-slice pre-call preparation and post-call materialization coordination, plus the shared structured-output seam implementation.

## 4. Defaults & Overrides
- Co-locates bounded in-memory schema caches and contract registries, catalog-backed capability detection, strict/lenient local binding, and independently replaceable mode-specific projection strategies.
- Block registration wires the cross-slice coordinator and replaces the shared structured-output fallback at the Provided tier; prompt-based JSON projection is an optional feature slice not enabled by default, and deterministic per-service overrides are configured explicitly via the module builder.

## 5. Invariants
### Purity & Projection
- **EID-01** MUST remain pure zero-I/O in-process execution with no conversation-state coupling.
- **EID-02** MUST project contracts strictly into provider-neutral representations; vendor-specific JSON Schema transformations belong exclusively to provider adapters.

### Negotiation
- **EID-03** MUST evaluate model capabilities exclusively via three-state catalog facts (Supported / Unsupported / Unknown) and explicit overrides without model-name heuristics; Unknown MUST NOT be treated as Unsupported, and prompt-based JSON mode MUST require explicit opt-in rather than silent degradation when native structured output is Unsupported (fail fast instead).

### Materialization & Streaming
- **EID-04** MUST keep extraction, local syntax repair, schema validation, and typed binding purely local and deterministic; MUST NEVER implicitly re-invoke models or hold circuit-breaker state.
- **EID-05** MUST validate extracted payloads against the contract schema before typed binding and fail explicitly on empty or invalid payloads — never returning success with a null model.
- **EID-06** MUST treat streaming partial output as provisional until full payload validation succeeds.

### Schema & Runtime Safety
- **EID-07** MUST separate logical contract identity from version.
- **EID-08** MUST avoid shared mutable reflection or nullability-inspection state across threads during schema generation.
- **EID-09** MUST exclude raw model response payloads from logs and metrics by default.

</manifest>
