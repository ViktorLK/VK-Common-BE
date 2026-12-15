<manifest requires="CS.04, CS.08, OR.02, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Synapse, VK.Blocks.MultiTenancy, VK.Blocks.Persistence, VK.Blocks.Persistence.EFCore, Microsoft.AspNetCore.App" forbidden="VK.Blocks.AI.Cortex, VK.Blocks.AI.Eidos, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.Psyche*, VK.Blocks.AI.MEAI*, VK.Blocks.AI.AgentFramework, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.Synapse.EFCore Manifest

Optional official EF Core preset for AI.Synapse state; owns standard table mapping and EF-backed adapters for connection storage, protected credential lookup, cost ledger and cumulative quota counters, delegates routing, quota and cost policy to AI.Synapse and schema migration to the Host.

## 1. Ownership
- **Owns**: None (official optional preset of AI.Synapse-owned state persistence and the Host-owned secret storage row).
- **Delegates**: OWN-ROUTE, OWN-CONN-HEALTH, OWN-CREDENTIAL-REF, OWN-COST, OWN-CUMULATIVE-QUOTA → AI.Synapse; OWN-SECRET-STORE → Host

## 2. Boundaries
- **Non-goals**: EF Core migrations, DbContext hosting, and key-ring management/rotation of the data-protection provider (reconsider when a managed secret vault adapter is introduced).
- Adapters are registered as process-wide singletons because AI.Synapse consumes them from singleton routing paths; database access is therefore scope-per-operation, never captured from the caller's scope.

## 3. Public Surface
- Block marker and registration entry point, depending on AI.Synapse and Persistence.EFCore.
- Persistence entities for connections, cost ledger and cumulative quota tables.
- The credential protection purpose identifier, shared so that Host-side writers protect keys compatibly.

## 4. Defaults & Overrides
- Replaces AI.Synapse's in-memory/configuration fallbacks for connection store, credential resolver, cost ledger and cumulative quota store upon registration.

## 5. Invariants
### Tenant & Schema
- **SYE-01** Every table MUST be tenant-scoped with tenant-leading composite keys where business keys are not globally unique, and explicit length bounds on all string columns.
### Credentials
- **SYE-02** API keys MUST be persisted only in protected form and unprotected on demand per call; plaintext is never cached, logged, or returned on unprotect failure (reason: failure surfaces as a typed result, not as a fallback to configuration).
- **SYE-03** The protection purpose identifier is a persisted-data contract; changing it orphans every stored key and requires a versioned migration.
### Lifetime
- **SYE-04** Singleton adapters MUST open a fresh DI scope per operation and never hold a DbContext across calls.

</manifest>
