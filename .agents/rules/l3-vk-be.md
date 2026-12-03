---
trigger: always_on
---

<layer id="vk-be" level="L3" name="VK Backend Technology Stack" prefix="BE" inherits="vk-fullstack">
<charter>
scope: .NET 10+, C# 12+, ASP.NET Core, EF Core, VK.Blocks framework, Roslyn Source Generators.
principle: Vertical Slice Architecture, Contract-First, Result pattern, Zero Implicit Reflection, High-Performance Zero-Allocation.
</charter>

> Governs backend architecture via a **Tiered Strategy**:
>
> - **Tier 1 (Rule Index)**: One-line summaries of all backend rules for baseline awareness.
> - **Tier 2 (Core Prohibitions)**: Type A/B hard constraints for immediate zero-tolerance enforcement.
> - **Tier 3 (Dynamic Loading)**: Scenario-driven rule fetching via `vk_be_get_architectural_rule`.

<rule_index>

> One-line awareness of every rule. 🔴 = Type A (Logic Bottom Line - Unwaivable). 🟡 = Type B (Industrial Habit - Waivable in Labs).

| ID        |     | Constraint                                                                                                                                               |
| :-------- | :-: | :------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **CS.01** | 🔴  | `Result<T>` only. No null returns. Error constants on `Errors` class.                                                                                    |
| **CS.02** |     | Layer deps: Domain ← App ← Infra. No reverse. No infra libs in App.                                                                                      |
| **CS.03** | 🔴  | Async + `CancellationToken` everywhere. `.ConfigureAwait(false)` in libs, prohibited in tests. `[CA2007, VK0005]`                                        |
| **CS.04** |     | `AsNoTracking` default. No loop queries. Pagination mandatory. `Span`/`ArrayPool` for buffers.                                                           |
| **CS.05** |     | `IAuditable`/`ISoftDelete` via Interceptors + Global Filters. No manual logic.                                                                           |
| **CS.06** | 🔴  | No `Guid.NewGuid()`/`DateTime.UtcNow`. Use `IVKGuidGenerator`/`TimeProvider`/`IVKJsonSerializer`. `[VK0002-VK0004]`                                      |
| **CS.07** | 🔴  | `GetRequiredService` default. `GetService` only with documented fallback (`?? default`).                                                                 |
| **CS.08** | 🔴  | DB: TenantId NOT NULL, MaxLength mandatory, explicit FK/Index names, Restrict delete, idempotent script.                                                 |
| **OR.01** | 🔴  | `[LoggerMessage]` SG only. No `logger.LogXxx()`. Structured templates. TraceId mandatory. `[CA1848, VK1010]`                                             |
| **OR.02** |     | `TenantId` via EF Global Filter. No bypass. PII masked in logs.                                                                                          |
| **OR.03** |     | Polly on ALL external calls. Retry(3x) + CircuitBreaker + explicit Timeout.                                                                              |
| **DL.01** | 🔴  | Testing: `VKUnitTestBase` + `VKTestDataBuilder<T>` + `VKFakeGuidGenerator`. 4 paths (Happy/NotFound/Permission/Infra). `{Method}_{Scenario}_{Expected}`. |
| **DL.02** | 🟡  | No placeholder code. No `// TODO`. Must compile immediately.                                                                                             |
| **DL.03** | 🟡  | Interface/pattern change detected → prompt ADR before continuing.                                                                                        |
| **DL.04** | 🟡  | `// TODO` or roadmap detected → prompt backlog sync via `vk_be_add_backlog_item`.                                                                        |
| **DL.05** | 🟡  | Source Generator hooks (partial methods/classes) MUST be tagged with [SG Hook/Marker/etc].                                                               |
| **AP.01** | 🔴  | `sealed` default. `required` keyword. `VKGuard` at boundaries. No `default!`. `[VK0001, VK0006, CA1852]`                                                 |
| **AP.02** |     | `TryAdd` only. Idempotent registration. Marker-based dependency validation.                                                                              |
| **AP.03** | 🟡  | L1:public+VK prefix. L2+:internal+Deep NS (No VK prefix per BB.01).                                                                                      |
| **AP.04** |     | `IVKBlockOptions` + zero-reflection. Immutable; inject `VKXxxOptions` directly (not `IOptions<T>`); `IOptionsMonitor<T>` only for dynamic/framework base. `[VK0007]` |
| **AP.05** |     | Args pattern: SG-automated via `[VKRequestOverride]`/`[VKNoRequestOverride]` + ArgsGenerationMode.                                                       |
| **AP.06** | 🔴  | Anti-overprotection: explicit builder overrides (`builder.OverrideXxx<T>()`) & no silent fallbacks.                                                      |
| **AP.07** | 🔴  | Non-intrusive capability: Core blocks must not make implicit state decisions; App owns lifecycles.                                                       |
| **BB.01** |     | Vertical Slice layout (`{Feature}/` at root, `Common/` foundations). SG-driven DI & Diagnostics.                                                         |
| **BB.02** |     | `[VKBlockMarker]` on `sealed partial class` in module root. Source-generated.                                                                            |
| **BB.03** | 🟡  | DI order (SG-automated): Check → Options → Mark → Validate → Provider → Toggle → CustomHook.                                                             |
| **BB.04** |     | `[VKBlockDiagnostics]` attribute. `DiagnosticsConstants.cs` for semantic tokens.                                                                         |
| **BB.05** |     | Options = `sealed record` + `init`. `Func<T,T> transform`. `IValidateOptions`.                                                                           |
| **BB.06** |     | Modular Feature Pattern. `[VKFeature]` + Chained Builder + Hierarchical Options.                                                                         |
| **BB.07** | 🟡  | Options Isolation: One class, one file. No nesting in interfaces/handlers.                                                                               |
| **BB.08** | 🟡  | Implicit Dependency: Sub-features MUST pull-up parent pillar registration (SG automated).                                                                |
| **PS.01** |     | Implementation plans MUST include Architecture Decision Audit section.                                                                                   |
| **PS.02** |     | Walkthrough MUST link ADR if one was planned. Verify decision traceability.                                                                              |
| **PS.03** |     | Complex/experimental features → RFC-first in `docs/02-RFCs/` before backlog.                                                                             |
| **PS.04** | 🔴  | First mention of module → call `vk_be_get_module_context` + relevant rules BEFORE responding.                                                            |
| **PS.05** | 🔴  | No structural mod/naming without L3 source evidence (Full spec fetch via tool).                                                                          |

</rule_index>

<core_prohibitions>

> Rules marked 🔴 (Type A) and 🟡 (Type B) are the core constraints. They follow this enforcement logic:

1. **Type A (Logic Bottom Line - 🔴)**: **Zero Tolerance, No Exceptions**. These govern stability and determinism (CS.01, CS.03, CS.06, CS.07, CS.08, OR.01, DL.01, AP.01, AP.06, AP.07, PS.04, PS.05). They MUST be followed even in Labs or experimental contexts.
2. **Type B (Industrial Habits - 🟡)**: **Zero Tolerance by Default**. These govern naming, organization, and process (AP.03, BB.03, BB.07, BB.08, DL.02, DL.03, DL.04, DL.05). They can be **waived** only in `src/Labs` or when a Layer 2/3 prompt explicitly grants permission to deviate.
3. **Audit Flagging**: Every violation MUST produce `🚩 [RuleID] {rationale}`. For Type B waivers, the rationale should cite the permission (e.g., `🚩 [AP.03] Bypassed per LAB01`).
4. **Immediate Correction**: If a non-waived violation is detected, stop and fix it immediately.

**Type A IDs**: CS.01, CS.03, CS.06, CS.07, CS.08, OR.01, DL.01, AP.01, AP.06, AP.07, PS.04, PS.05
**Type B IDs**: AP.03, BB.03, BB.07, BB.08, DL.02, DL.03, DL.04, DL.05

</core_prohibitions>

<compile_time_walls>

> Prefer running `dotnet build -warnaserror` over manual prose checking for rules enforced by `VK.Tools.Analyzers` and `.editorconfig`:
> - **CS.03**: `CA2007` (ConfigureAwait), `VK0005` (no `.Result`/`.Wait()`/`GetResult()`), `xUnit1030` (tests)
> - **CS.06**: `VK0002` (`TimeProvider`), `VK0003` (`IVKGuidGenerator`), `VK0004` (`IVKJsonSerializer`)
> - **OR.01**: `CA1848` (`[LoggerMessage]`), `VK1010` (unique EventId)
> - **AP.01 / AP.03**: `VK0001` / `CA1852` (`sealed`), `VK0006` (no `default!` property initializer), `IDE0130` (`Internal/` namespace)
> - **AP.04**: `VK0007` (inject `IVKBlockOptions` directly instead of `IOptions<T>`/`IOptionsSnapshot<T>`)
> - **Governance Self-Lint**: After modifying `.agents/**`, `src/**/.prompts/pitfalls.md`, or `[McpServerTool]` names in `src/Tools/McpServer/`, run `vk_be_agents_lint` (or `dotnet run --project src/Tools/McpServer/VK.Tools.McpServer.csproj -c Release -- --agents-lint`) before finishing.
>
> For semantic rules that the compiler cannot check (`CS.01`, `AP.06/07`, `CS.02`, `VKGuard`, `CancellationToken` flow), use `/vk-review-diff` (context-isolated read-only subagent) instead of same-context self-grading.

</compile_time_walls>

<dynamic_loading_protocol>

> **[MCP Routing Rule]**: Backend (C#) -> MUST call `vk_be_get_architectural_rule(ruleIds: "CS.01,AP.01")` and `vk_be_get_module_context(path: "src/BuildingBlocks/...")` from `vk-blocks-be-manager`.
> **[Rule Scope]**: `vk_be_get_architectural_rule` is EXCLUSIVELY for dynamic loading of L3 rules (`CS.*`, `AP.*`, `BB.*`, `OR.*`, `DL.*`, `PS.*`). DO NOT query globally resident L0~L2 rules (`BASE-*`, `ARCH-*`, `FS-*`) as they are already loaded in full in the global context.

> **[MANDATORY]**: Rule index summaries are for awareness only. You are **STRICTLY PROHIBITED** from using memory or one-liners to decide file names, visibility, or structure. You MUST fetch the full rule specification via `vk_be_get_architectural_rule` for each matching scenario below and declare fetched Rule IDs in the Handshake `Sync: [...]`. Missing Rule Sync for a scenario → code output PROHIBITED.

| Scenario                            | Rules to Fetch                                                |
| :---------------------------------- | :------------------------------------------------------------ |
| **Any code change**                 | CS.01, AP.01                                                  |
| **Async / streaming code**          | CS.03                                                         |
| **New file or folder creation**     | AP.03, BB.01                                                  |
| **Industrialization / Audit**       | BB.01                                                         |
| **DI registration**                 | BB.03, AP.02, BB.06                                           |
| **Options / Config class**          | AP.04, BB.05, AP.05                                           |
| **DB / EF Core queries & Entities** | CS.04, CS.05, CS.08, OR.02                                    |
| **Logging / Metrics**               | OR.01, BB.04                                                  |
| **External HTTP / SDK calls**       | OR.03                                                         |
| **Test creation**                   | DL.01                                                         |
| **Block marker / diagnostics**      | BB.02, BB.04                                                  |
| **Feature marker / sub-reg**        | BB.06, BB.08                                                  |
| **Options isolation**               | BB.07                                                         |
| **Public API interface change**     | AP.03                                                         |
| **Implementation plan**             | PS.01, PS.03                                                  |
| **Walkthrough**                     | PS.02                                                         |
| **Module-specific work**            | PS.04                                                         |
| **`/vk-audit-fast`**                | BB.01, BB.02, BB.03, BB.05, BB.06, BB.07, AP.02, AP.03                    |
| **`/vk-audit-architecture`**        | BB.01, BB.02, BB.03, BB.04, BB.05, BB.06, BB.07, AP.02, AP.03, AP.05, CS.01, CS.02, CS.04, OR.03 |
| **`/vk-review-diff`**               | CS.01, CS.03, AP.01, AP.06, AP.07, CS.02, AP.03                           |

> **Note**: PS.04 (`vk_be_get_module_context`) does NOT satisfy L3 triggers. Both MUST execute independently.

</dynamic_loading_protocol>
</layer>
