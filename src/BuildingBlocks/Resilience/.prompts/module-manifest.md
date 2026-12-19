<manifest requires="OR.03, AP.05, AP.06" allowed="VK.Blocks.Core, Polly, Polly.RateLimiting, System.Threading.RateLimiting, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Http, Microsoft.Extensions.Diagnostics.HealthChecks" forbidden="VK.Blocks.Persistence*, VK.Blocks.Caching*, VK.Blocks.Web*, Microsoft.EntityFrameworkCore*, StackExchange.Redis*">

# VK.Blocks Resilience Manifest

Owns domain-agnostic, single-node resilience execution primitives and report-driven health state machines; delegates inbound HTTP rate limiting to Web.Resilience.

## 1. Ownership
- **Owns**: OWN-RES-PIPELINE, OWN-RES-RETRY, OWN-RES-TIMEOUT, OWN-RES-ADMISSION, OWN-RES-HEALTH, OWN-RES-STREAMING, OWN-RES-FALLBACK-CHAOS, OWN-RES-HTTP
- **Delegates**: OWN-RES-WEB-RATELIMIT → Web.Resilience

## 2. Boundaries
- **Non-goals**: Distributed circuit/rate-limit state and multi-step workflow compensation (reconsider when single-node isolation cannot meet deployment guarantees).
- Never owns failover candidate selection, routing priority, caller budget accounting, or business error classification; callers supply partition keys, retry predicates, and outcome reports.

## 3. Public Surface
- Declarative pipeline composition, named pipeline registry, and a unified executor for result, throwing, and streaming calls.
- Execution-wrapping policies: retry with budget, timeout, bulkhead, rate limiting, fallback, and chaos injection.
- Partitioned circuit breakers with health snapshots, outcome/cooldown reporting, and manual isolation/reset.
- Outbound HTTP handler integration, per-call override contracts, and circuit-breaker health checks.

## 4. Defaults & Overrides
- Named pipeline registry is pre-seeded (default, HTTP, database, cache); an explicit no-op executor is the disabled-state fallback.

## 5. Invariants
### Execution
- **RES-01** MUST propagate caller cancellation immediately, never retrying, timing out, or recording it as a failure.
- **RES-02** MUST enforce per-attempt and total timeouts independently and cap retry delays by configured maximum and upstream retry-after hints.
- **RES-03** MUST suppress retries for operations marked non-idempotent and after a stream commits its first chunk; mid-stream failures terminate without replay.
- **RES-04** MUST consult the retry budget before each retry and surface exhaustion as a distinct rejection, not the underlying failure.
- **RES-05** MUST evaluate admission gates atomically per partition key and surface rejections as typed failures (result paths) or typed exceptions (throwing paths).
- **RES-06** MUST keep chaos injection disabled unless explicitly configured with rate and predicate.
- **RES-13** MUST enforce cross-layer maximum total attempt caps when specified on execution context and keep metric tags low-cardinality (never emit partition keys as metric tags).

### Health State Machines
- **RES-07** MUST keep manual isolation authoritative over outcome-driven transitions until explicitly reset.
- **RES-08** MUST accept outcome and cooldown reports independently of execution wrapping (reason: external governors drive health without re-executing calls).
- **RES-09** [Retired] Trip-threshold algorithm details; see OWN-RES-HEALTH in the ownership map.
- **RES-10** MUST extend open cooldowns monotonically (max of existing and reported), never shortening them.
- **RES-11** MUST bound half-open trial concurrency, keep snapshot reads side-effect free, and release trial leases on completion, fault, or cancellation.

### HTTP
- **RES-12** MUST propagate retry-after metadata from transient HTTP failures into the execution context and resolve named pipelines at send time (reason: registry may be configured after client construction).

</manifest>
