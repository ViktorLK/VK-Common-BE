<manifest requires="CS.01, CS.03, CS.04, CS.05, CS.06, CS.08, OR.01, OR.02, AP.01, AP.02, AP.03, BB.02" allowed="VK.Blocks.Core, VK.Blocks.AI, VK.Blocks.AI.Psyche, VK.Blocks.Persistence, VK.Blocks.Persistence.EFCore, Microsoft.EntityFrameworkCore*, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options" forbidden="VK.Blocks.AI.Cortex, VK.Blocks.AI.Eidos, VK.Blocks.AI.Afferent, VK.Blocks.AI.Efferent, VK.Blocks.AI.Corpus, VK.Blocks.AI.Engram, VK.Blocks.AI.MEAI*, VK.Blocks.AI.Synapse, VK.Blocks.AI.AgentFramework, OpenAI*, Azure*, Ollama*, Mscc.*">

# VK.Blocks AI.Psyche.EFCore Manifest

Optional official EF Core preset persistence adapter (`ARCH-04`) implementing `AI.Psyche` storage contracts (`Echo`, `Session`, `Persona`, `Directive`, `Pattern`, `Profile`, `Knowledge`) via `VK.Blocks.Persistence.EFCore`; delegates domain rules to `AI.Psyche` and database migrations/DbContext hosting to `Host`.

## 1. Ownership
- **Delegates**: OWN-HISTORY-MODEL → AI.Psyche, OWN-SESSION-MODEL → AI.Psyche, OWN-PERSONA-DIRECTIVE → AI.Psyche, OWN-KEYWORD-KNOWLEDGE → AI.Psyche, OWN-HISTORY-PERSIST → Host, OWN-CONTEXT-RESOLUTION → Host

## 2. Boundaries
- **Non-goals**: Owning domain invariants or prompt assembly logic (`AI.Psyche`), session-boundary orchestration (`AI.Cortex`), enterprise RAG vector indexes (`AI.Corpus`), long-term memory (`AI.Engram`), or EF Core migrations (`Host`).
- **Aggregate Rehydration Seam (`ARCH-01`, `ARCH-07`)**: Interacts with `AI.Psyche` public contracts and `internal` aggregate `Rehydrate(...)` factories via friend-assembly grant (`InternalsVisibleTo` from `AI.Psyche`) so `Rehydrate` never leaks onto the public API surface, while maintaining strictly unidirectional project references.

## 3. Public Surface
- `VKAIPsycheEFCoreBlock` marker (`Dependencies = [typeof(VKAIPsycheBlock), typeof(VKPersistenceEFCoreBlock)]`, `Toggleable = false`) and registration extensions.
- EF Core persistence entities (`VKPsycheEchoEntity`, `VKPsycheSessionEntity`, `VKPsychePersonaEntity`, `VKPsycheDirectiveEntity`, `VKPsychePatternEntity`, `VKPsycheProfileEntity`, `VKPsycheKnowledgeEntity`, `VKPsycheKnowledgeKeyEntity`) and generated entity/aggregate repositories and mappers.

## 4. Defaults & Overrides
- Deterministically overrides `AI.Psyche`'s `InMemory` fallback stores (such as `IVKEchoStore`) when registered by the host (`AP.02` infrastructure override exception).
- `Host` retains full authority to supply custom store implementations or exclude `AI.Psyche.EFCore` entirely (`OWN-HISTORY-PERSIST`, `OWN-CONTEXT-RESOLUTION`).

## 5. Invariants
- **PSE-01** MUST operate strictly as an optional EF Core adapter invoking only `AI.Psyche` public ports and `internal` `Rehydrate(...)` mapper seams without introducing reverse dependencies (`ARCH-01`, `ARCH-07`).
- **PSE-02** MUST enforce `IVKTenantScoped` (`TenantId NOT NULL`, leading tenant indexes) and explicit `[MaxLength]` bounds on all string/JSON columns (`CS.08`); normalized child tables (`VKPsycheKnowledgeKeyEntity`) inherit tenant isolation via parent navigation.
- **PSE-03** MUST default read queries to `.AsNoTracking()`, use compiled or bounded paginated queries (`CS.04`), and execute bulk deletions via set-based `ExecuteDeleteAsync`.
- **PSE-04** MUST execute `EchoStore.DeleteBySessionAsync` idempotently under EF Core Global Query Filters without `IgnoreQueryFilters()` (`OR.02`).
- **PSE-05** MUST delegate `IAuditable` / `ISoftDelete` lifecycle population to `VK.Blocks.Persistence.EFCore` interceptors (`CS.05`) and leave EF Core migrations strictly to `Host` (`CS.08`).
- **PSE-06** MUST measure database operation durations via injected `TimeProvider` (`CS.06`) and emit logs/metrics exclusively through `[VKBlockDiagnostics<VKAIPsycheEFCoreBlock>]` and `[LoggerMessage]` (`OR.01`).

</manifest>
