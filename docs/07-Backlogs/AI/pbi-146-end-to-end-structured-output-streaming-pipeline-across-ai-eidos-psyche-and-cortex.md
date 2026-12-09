---
id: '#146'
title: End-to-End Structured Output Streaming Pipeline Across AI, Eidos, Psyche, and Cortex
module: AI
category: feature
parent: 
legacy_id: 
type: feature
priority: P2
status: todo
sprint: 
points: 8
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-09
closed: 
refs:
  rules:
  - CS.01
  - CS.03
  - AP.03
  - DL.03
  docs:
  - /docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md
commits: []
---
# Task: End-to-End Structured Output Streaming Pipeline Across AI, Eidos, Psyche, and Cortex
**ID**: #146
**Target**: `src/BuildingBlocks/AI,src/BuildingBlocks/AI.Eidos,src/BuildingBlocks/AI.Psyche,src/BuildingBlocks/AI.Cortex`
**Ref**: CS.01,CS.03,AP.03,DL.03,/docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md

## 📝 Description
### 1. Problem / Context
Consolidates legacy PBIs `#050`, `#047`, and `#066` under the post-ADR-AI-24 architecture:
- Basic plain-text streaming (`ExecuteStreamingAsync` + TTFT + `EchoSave`) is already implemented in `AI.Psyche` (`DefaultPsychePipelineExecutor`), but structured output streaming is explicitly rejected with `StreamingStructuredOutputNotSupported`.
- Legacy `#047` predated `/docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md` and assumed `AI.Eidos` could directly wrap `AI.Psyche` streaming chunks, which now violates `ARCH-01` (`AI.Eidos` forbids `AI.Psyche`).
- `IVKStructuredOutputProcessor` in `VK.Blocks.AI` currently exposes only non-streaming `PrepareAsync` + `Complete`.
- `DefaultStreamingParser` in `AI.Eidos` currently re-parses and emits full speculative JSON property snapshots per token ($O(N^2)$) instead of incremental field/text deltas, and `AI.Psyche` streaming does not run `IVKPsycheMiddleware` before `After` stages (`OutputEffects` / `EchoSave`).

### 2. Proposed Changes
- **Step 1 (ADR & Seam in `VK.Blocks.AI`)**: Author an ADR (`DL.03`) extending `IVKStructuredOutputProcessor` with a streaming structured output seam (provisional incremental chunks + end-of-stream sealing into `VKStructuredOutputResult`).
- **Step 2 (`AI.Eidos` Incremental Parser & Sealing)**: Upgrade `IVKStreamingParser` / `EidosStructuredOutputProcessor` to emit incremental field/text deltas (or RFC 6902 patches for complex schemas) with bounded memory while preserving `EID-06` (provisional partial output until full schema validation and typed binding succeed at end-of-stream).
- **Step 3 (`AI.Psyche` & `AI.Cortex` Bridge)**: Lift the `StreamingStructuredOutputNotSupported` guard in `DefaultPsychePipelineExecutor.ExecuteStreamingAsync` when a streaming structured output bridge/processor is active, ensuring end-of-stream materialization and `IVKNaturalLanguageContent` projection execute **before** `After` stages (`AI.Efferent.OutputEffects` and `AI.Psyche.EchoSave`) without adding any `AI.Psyche -> AI.Eidos/AI.Cortex` dependency (`PSY-01`). Surface provisional structured deltas and final `StructuredData` through `VKChatTurnStreamingChunk`.
- **Step 4 (Host SSE Adoption)**: Enable downstream hosts (e.g., `PersonaWeavePulsar`) to consume structured mode headers and incremental content chunks over SSE.

## ✅ DoD (Definition of Done)
- [ ] End-to-End Structured Output Streaming Pipeline Across AI, Eidos, Psyche, and Cortex
- [ ] 子 Story / Task に分解完了（各子 PBI の parent に本 ID を指定）
- [ ] 承認済み RFC ドキュメント（`docs/02-RFCs/`）の紐付け確認