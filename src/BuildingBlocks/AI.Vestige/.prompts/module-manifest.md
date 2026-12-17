<manifest requires="CS.01, CS.03, CS.06, CS.07, OR.01, AP.01, AP.02, AP.03, AP.04, AP.06, BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07" allowed="VK.Blocks.Core, VK.Blocks.AI, Microsoft.Extensions.Diagnostics.HealthChecks, Microsoft.Extensions.Hosting.Abstractions" forbidden="VK.Blocks.AI.*, Microsoft.Extensions.AI*, Microsoft.Agents.AI*, OpenAI*, Azure*, Ollama*, Mscc.*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks AI.Vestige Manifest

Best-effort, non-blocking, Fail-Open AI audit capture block; owns bounded async capture, capture-level resolution, pre-enqueue one-way redaction, split-TTL retention cleanup, runtime health monitoring, and read-only keyset query ports; delegates durable persistence and secret management to the host.

## 1. Ownership
- **Owns**: OWN-AUDIT-CAPTURE, OWN-AUDIT-COMPLIANCE
- **Delegates**: OWN-PORT-CONTRACT → AI, OWN-PORT-ERRORS → AI, OWN-AUDIT-PERSISTENCE → Host, OWN-SECRET-STORE → Host, OWN-CROSS-STORE-ERASURE → AI.Cortex

## 2. Boundaries
- **Non-goals**: Quality evaluation / A/B testing (`AI.Probe`), BI dashboards and real-time alerting, and transactional business-ledger delivery (use Messaging Outbox for business events that cannot be lost).
- **Non-goals (deferred)**: Idempotent cross-store erasure and integrity hash chaining (reconsider when a regulated compliance consumer is confirmed).
- **Consistency & Failure Semantics**: Capture is best-effort and eventually consistent with async batch flush latency; queries read committed rows in descending `(CreatedAt, AuditId)` order without global watermarks. Explicit Fail-Closed mode surfaces queue-full errors on enqueue only and does not provide crash-proof transactional guarantees.

## 3. Public Surface
- Provided-tier audit sink replacing the AI core's NoOp sink.
- Capture, level-resolution, redaction, retention, and query slices, each replaceable through explicit builder overrides.
- Read-only audit query port for downstream consumers and a runtime health check for queue backlog and sustained write failures.

## 4. Defaults & Overrides
- Bounded in-memory writer/reader store and regex-based pre-enqueue redactor as Fallback defaults; durable stores (e.g., `AI.Vestige.EFCore`) are host-provided.

## 5. Invariants
- **VST-01** MUST stay non-blocking and Fail-Open by default; queue saturation applies the configured drop policy and records drop metrics (Fail-Closed is explicit opt-in).
- **VST-02** MUST default to metadata-only capture; raw payloads require explicit opt-in, are length-bounded, and self-audit records are skippable to prevent loops.
- **VST-03** MUST keep metadata records structurally separated from erasable payload bodies with independent split-TTL cleanup.
- **VST-04** MUST expose audit reads with constrained filters and keyset (cursor) pagination only.
- **VST-05** MUST never write raw payloads or secrets into its own logs or telemetry.
- **VST-06** MUST fail host startup when payload capture is enabled without a registered redactor; runtime redaction failure MUST drop the payload while retaining metadata.

</manifest>
