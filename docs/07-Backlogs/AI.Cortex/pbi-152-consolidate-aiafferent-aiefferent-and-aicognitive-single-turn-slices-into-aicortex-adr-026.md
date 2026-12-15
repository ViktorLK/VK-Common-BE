---
id: '#152'
title: Consolidate AI.Afferent, AI.Efferent, and AI.Cognitive Single-Turn Slices into AI.Cortex (ADR-026)
module: AI.Cortex
category: feature
parent: 
legacy_id: 
type: feature
priority: P1
status: todo
sprint: 
points: 8
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-14
closed: 
refs:
  rules:
  - ARCH-04
  - ARCH-10
  - BB.06
  - BB.08
  - BASE-12
  docs:
  - /docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md
commits: []
---
# Task: Consolidate AI.Afferent, AI.Efferent, and AI.Cognitive Single-Turn Slices into AI.Cortex (ADR-026)
**ID**: #152
**Target**: `src/BuildingBlocks/AI.Cortex, src/BuildingBlocks/AI.Afferent, src/BuildingBlocks/AI.Efferent, src/BuildingBlocks/AI.Cognitive`
**Ref**: ARCH-04,ARCH-10,BB.06,BB.08,BASE-12,/docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
## Problem / Context
Per ADR-026, single-turn dialogue shell capabilities are currently split across 4 separate packages (`AI.Cortex`, `AI.Afferent`, `AI.Efferent`, `AI.Cognitive`) with identical dependency graphs (`Core`, `AI`, `AI.Psyche`, `Microsoft.Extensions.*.Abstractions`), violating `ARCH-04` (Packaging Integrity). This causes high host DI/reference overhead, fragmented pipeline stage ordering across packages, and overlapping responsibilities.

## Current State
- `AI.Cortex/Cognition` (new `Intent` / `Attention` / `Appraisal` hierarchy) is already introduced in `AI.Cortex`.
- Legacy packages `AI.Afferent`, `AI.Efferent`, and `AI.Cognitive` still exist; `Ingress` and `Egress` slices have not yet been migrated into `AI.Cortex`, and host references / old packages have not been decommissioned.

## Proposed Changes (per ADR-026)
1. **Migrate `Ingress` slices (`AI.Afferent` -> `AI.Cortex/Ingress/`)**:
   - Add parent feature `IngressFeature` (`[VKFeature(typeof(VKAICortexBlock))]`, `VKIngressOptions.Enabled`).
   - Migrate `IngressText`, `IngressAudio`, `IngressGuardrails`, and `IngressTokenics` under `AI.Cortex/Ingress/` with `[VKFeature(typeof(IngressFeature), SectionName = "...")]`, unified namespace `VK.Blocks.AI.Cortex`, and `VKCortexPipelineScheduler` ordering.
   - Defer/hand off `Environment`, `IngressSensors`, and `Situation` to `AI.Somatic` (`Presence / Sensors`).
2. **Migrate `Egress` slices (`AI.Efferent` -> `AI.Cortex/Egress/`)**:
   - Add parent feature `EgressFeature` (`[VKFeature(typeof(VKAICortexBlock))]`, `VKEgressOptions.Enabled`).
   - Migrate `EgressText`, `EgressAudio`, `EgressGuardrails`, and `OutputEffects` under `AI.Cortex/Egress/` with `[VKFeature(typeof(EgressFeature), SectionName = "...")]`.
3. **Finalize `Cognition` & Decommission Legacy Packages**:
   - Ensure `AI.Cortex/Cognition` (`Intent`, `Attention`, `Appraisal`) covers all required single-turn cognition capabilities; retire `AI.Cognitive`'s duplicate `Planning`, `Reflection`, and local circuit breaker.
   - Enforce `RegisterByDefault = false` on cost/modality-dependent slices (`Attention`, `Appraisal`, `IngressAudio`, `EgressAudio`) per `BASE-04` / `AP.06`.
   - Re-allocate diagnostics offsets, update `AI.Cortex/.prompts/module-manifest.md` (within `MAN-011` limits) and `/docs/03-Architecture/AI.Cortex/README.md`, and update `ownership-map.md`.
   - Switch host consumers (e.g., `PersonaWeavePulsar` / labs / samples) to `VK.Blocks.AI.Cortex` and remove legacy `AI.Afferent`, `AI.Efferent`, and `AI.Cognitive` projects from the solution.

## Acceptance Criteria
- [ ] `Ingress` (`IngressText`, `IngressAudio`, `IngressGuardrails`, `IngressTokenics`) and `Egress` (`EgressText`, `EgressAudio`, `EgressGuardrails`, `OutputEffects`) are consolidated under `src/BuildingBlocks/AI.Cortex/` following the 3-tier hybrid Feature structure (`BB.06`, `BB.08`).
- [ ] All single-turn pipeline stages are deterministically ordered via `VKCortexPipelineScheduler` while preserving `ARCH-10` purity in `TurnOrchestration`.
- [ ] `AI.Afferent`, `AI.Efferent`, and `AI.Cognitive` projects are removed from the solution and host/sample references are updated.
- [ ] `AI.Cortex` manifest, architecture doc, `ownership-map.md`, and `dotnet build -warnaserror` / tests pass cleanly.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `src/BuildingBlocks/AI.Cortex, src/BuildingBlocks/AI.Afferent, src/BuildingBlocks/AI.Efferent, src/BuildingBlocks/AI.Cognitive`
- **Reference**: ARCH-04,ARCH-10,BB.06,BB.08,BASE-12,/docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md

## ✅ DoD (Definition of Done)
- [ ] Consolidate AI.Afferent, AI.Efferent, and AI.Cognitive Single-Turn Slices into AI.Cortex (ADR-026)
- [ ] 子 Story / Task に分解完了（各子 PBI の parent に本 ID を指定）
- [ ] 承認済み RFC ドキュメント（`docs/02-RFCs/`）の紐付け確認