---
name: vk-draft-impl-plan
description: Create a Contract-First implementation plan and execution graph specification (PS.01 audit, BB.01 vertical slice layout, CS.01 error matrix, DI/SG plan, and execution slices/gates) using docs/00-Blueprints/Plan-ContractAndImplementationBlueprint.md.
---

# Skill: Draft Implementation Plan & Execution Graph (`BASE-01`, `PS.01`)

Use this skill before writing code for a non-trivial feature, story, or cross-module refactoring to lock down contracts, vertical slice layout, execution slices/gates, and human sign-off boundaries.

## Steps

1. **Bootstrap Context & Pitfalls (`PS.04`, `BASE-14`)**:
   - Call `vk_be_get_module_context` on the target `src/BuildingBlocks/{ModuleName}` (this auto-loads `/src/.prompts/pitfalls.md`, `industrial-dna.md`, and the module's `module-manifest.md` / `pitfalls.md`).
   - Top-up missing L3 rules via `vk_be_get_architectural_rule` from:
     - `PS.01, BB.01, BB.02, BB.03, BB.05, BB.06, BB.07, CS.01, CS.03, AP.01, AP.03, AP.05, AP.06`

2. **Clarify Ambiguities (`BASE-10`)**:
   - Inspect affected modules and dependencies first.
   - If business intent, public contract compatibility, or slice boundaries have real ambiguity, ask concise clarifying questions (or suggest `/grill-me` for complex multi-module stories) before drafting; otherwise state explicit assumptions.

3. **Draft Specification & Execution Graph**:
   - Read `docs/00-Blueprints/Plan-ContractAndImplementationBlueprint.md`.
   - Produce Sections 1–6 concisely: mark non-applicable sections `N/A`, avoid repeating compiler-enforced rules (`VK0001`–`VK0006`, `CA1848`, `CA2007`, `IDE0130`), and explicitly declare in Section 6:
     - **Execution Mode**: `Single-Agent` (default) vs `Parallel Graph (/swarm)` (only when ≥2 slices have strictly disjoint file ownership).
     - **File Ownership Allowlist / Forbidden Paths**, **Objective Gates** (`dotnet build -warnaserror`, `vk_be_manifest_lint`, `/vk-review-diff`), and **`BASE-13` Loop Exits** (`DONE` / `BUDGET` / `STUCK`).
   - If Enums are added or modified, include running `VK.Tools.DocsGenerator` in the verification plan to keep `docs/05-DataDictionary/` synchronized.

4. **Human Gate (Wait for Approval)**:
   - Start with Handshake: `Active: [L0-L3:{Module}] | Context: {Path} | Sync: [{RuleID},...]`.
   - Present the specification and **pause for user approval** before starting implementation or spawning execution workers (unless the user explicitly instructed immediate execution).
   - End with `Audit: ✅ (verified: spec-plan)` or `Audit: 🚩 ...` plus assumptions.
