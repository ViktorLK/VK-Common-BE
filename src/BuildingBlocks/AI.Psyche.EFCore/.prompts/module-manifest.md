<manifest requires="CS.04, CS.05, CS.08, OR.02, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Psyche, VK.Blocks.Persistence, VK.Blocks.Persistence.EFCore" forbidden="VK.Blocks.AI.Cortex, VK.Blocks.AI.Eidos, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.Psyche.EFCore Manifest

Optional official EF Core preset for Psyche persistence on behalf of the Host; owns standard table mapping and the EF-backed conversation-history store, delegates domain models to AI.Psyche and schema migration to the Host.

## 1. Ownership
- **Owns**: None (official optional preset of the Host-owned history persistence row).
- **Delegates**: OWN-HISTORY-MODEL, OWN-SESSION-MODEL, OWN-PERSONA-DIRECTIVE, OWN-KEYWORD-KNOWLEDGE → AI.Psyche; OWN-HISTORY-PERSIST → Host

## 2. Boundaries
- **Non-goals**: EF Core migrations and DbContext hosting (reconsider when a shared migration bundle is introduced).
- Aggregate rehydration uses a friend-assembly seam granted by AI.Psyche, so reconstruction factories never appear on AI.Psyche's public surface; project references stay unidirectional.

## 3. Public Surface
- Block marker and registration entry point, depending on AI.Psyche and Persistence.EFCore.
- Persistence entities for the standard Psyche tables, plus source-generated repositories and mappers.

## 4. Defaults & Overrides
- Replaces AI.Psyche's in-memory conversation-history store with the EF-backed implementation upon registration.

## 5. Invariants
### Tenant & Schema
- **PSE-01** Every root table MUST be tenant-scoped with explicit length bounds on all string/JSON columns; normalized child tables inherit isolation through their parent (reason: child rows carry no tenant column).
### History Deletion
- **PSE-02** Session-scoped history deletion MUST be set-based, idempotent, and never bypass tenant query filters.

</manifest>
