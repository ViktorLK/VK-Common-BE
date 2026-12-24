<manifest requires="CS.04, CS.08, OR.01, OR.02, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Vestige, VK.Blocks.Persistence, VK.Blocks.Persistence.EFCore" forbidden="VK.Blocks.AI.Cortex, VK.Blocks.AI.Eidos, VK.Blocks.AI.Psyche*, VK.Blocks.AI.Synapse*, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.MEAI*, VK.Blocks.AI.AgentFramework, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.Vestige.EFCore Manifest

Optional official EF Core preset for AI.Vestige audit persistence on behalf of the Host; owns standard two-table entity mapping and EF-backed writer/reader stores, delegates audit capture policy to AI.Vestige and schema migrations to the Host.

## 1. Ownership
- **Owns**: None (official optional preset of the Host-owned audit persistence row).
- **Delegates**: OWN-AUDIT-CAPTURE, OWN-AUDIT-COMPLIANCE → AI.Vestige; OWN-AUDIT-PERSISTENCE → Host

## 2. Boundaries
- **Non-goals**: EF Core migrations, physical table partitioning DDL, and DbContext hosting (owned exclusively by the Host).

## 3. Public Surface
- Block marker and registration entry point depending on AI.Vestige and Persistence.EFCore.
- Two-table persistence entities and EF Core entity type configurations for metadata records and isolated payloads.

## 4. Defaults & Overrides
- Replaces AI.Vestige's bounded in-memory writer and reader fallbacks with EF-backed implementations upon registration.

## 5. Invariants
- **VSE-01** MUST separate metadata records and payloads into two tables with explicit string length bounds and composite tenant-leading indexes (logical `AuditId` link to stay partition-friendly).
- **VSE-02** MUST execute all reads with no-tracking and explicit tenant scoping, and all expiration deletes as bounded set-based batches.

</manifest>
