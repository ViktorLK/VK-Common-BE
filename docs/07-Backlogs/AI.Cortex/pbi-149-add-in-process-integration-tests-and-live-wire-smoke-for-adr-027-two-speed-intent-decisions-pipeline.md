---
id: '#149'
title: Add In-Process Integration Tests and Live Wire Smoke for ADR-027 Two-Speed Intent & Decisions Pipeline
module: AI.Cortex
category: task
parent: 
legacy_id: 
type: feature
priority: P2
status: todo
sprint: 
points: 5
rank: 
started: 
carry_over_count: 0
ready: true
estimate: 
created: 2026-12-10
closed: 
refs:
  rules:
  - DL.01
  - BASE-04
  - BASE-07
  docs:
  - /docs/04-ArchitectureDecisionRecords/AI/adr-027-declarative-intent-triage-contracts-and-two-speed-decision-r.md
commits: []
---
# Task: Add In-Process Integration Tests and Live Wire Smoke for ADR-027 Two-Speed Intent & Decisions Pipeline
**ID**: #149
**Target**: `/src/BuildingBlocks/AI.Cortex/Cognition/Intent, /src/BuildingBlocks/AI.MEAI/Decisions, /src/BuildingBlocks/AI.MEAI.Google, /src/BuildingBlocks/AI.MEAI.OpenAI`
**Ref**: /docs/04-ArchitectureDecisionRecords/AI/adr-027-declarative-intent-triage-contracts-and-two-speed-decision-r.md, DL.01, BASE-04, BASE-07

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
## Context / Problem
ADR-027 Phase 1 & Phase 2 implemented declarative `[VKIntentContract]` SourceGenerator plan emission, `IVKDecisionEngine`, Synapse `RequiresDecisions` capability filtering, Google (`POST /v1beta/decisions`) & OpenAI (`POST /v1/decisions`) wire clients, and `DefaultIntentRouter` two-speed execution with split `DecisionModelId` / `GenerationModelId`. Debugging these branches directly inside a full host application is slow, expensive, and non-deterministic (especially confidence fallback, explicit `EscalateTo`, anti-silent-downgrade, `ReplyGate` short-circuiting, and SLA timeout).

## Scope 1: In-Process DI Integration Tests (Fake `HttpMessageHandler` + `FakeTimeProvider`)
Wire real DI registrations (`AI` + `AI.Synapse` + `AI.MEAI` + `AI.MEAI.Google` / `AI.MEAI.OpenAI` + `AI.Cortex` + `AddVKIntent<TIntent>()`) with fake HTTP transport and `FakeTimeProvider`, verifying:
1. **Two-speed Stage 2 skip**: Stage 1 Decisions returns `ShouldReply = true, NeedsRecall = false` -> 1 Decisions HTTP request, 0 Eidos/Chat requests.
2. **Conditional Stage 2 Eidos generation**: `NeedsRecall = true` triggers Stage 2 `QueryCue` generation via Eidos and injects `<intent_context>` (`<gates>`, `<query_cue>`) into `VKPsycheContext`.
3. **Dual-model isolation**: Verify `DecisionModelId` is sent on Decisions HTTP payloads while `GenerationModelId` is sent on Eidos/Chat requests.
4. **Field-level confidence & escalation**:
   - Without `EscalateTo`: only fields below `MinConfidence` fall back to `TIntent.Default`.
   - With `EscalateTo = StructuredOutput`: low-confidence or unsupported Decisions explicitly escalate to Eidos with `Source = "LLM.Escalated.StructuredSeam"`.
5. **Anti-silent-downgrade (`BASE-04`)**: `Strategy = Decisions` without `EscalateTo` returns explicit `VKResult.Failure` when Synapse has no `SupportsDecisions` candidate or provider returns `DecisionsNotConfigured` / `DecisionsNotSupported`.
6. **`ReplyGate == false` short-circuit**: With `RespectShouldRespondGating = true`, Stage 2 is skipped and `VKPsycheContext` is completed so Main Chat is skipped.
7. **SLA budget timeout**: `FakeTimeProvider` / delayed HTTP handler triggers `BudgetShare` / `ExtractionTimeoutMs` and fails open with `Fallback.SLATimeout` + `TIntent.Default`.

## Scope 2: Minimal Live Wire Smoke (Opt-in)
Provide an opt-in manual smoke harness verifying real Google `/v1beta/decisions` and OpenAI `/v1/decisions` wire JSON request/response compatibility when API credentials are supplied.

## Acceptance Criteria
- All 7 in-process integration scenarios pass deterministically with zero external network calls.
- Generated `ApplyDecisionAnswers(...)` and host `IVKIntentTurnApplier<TIntent>` execution are verified end-to-end.
- Opt-in live wire smoke is documented and verified when credentials are available.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `/src/BuildingBlocks/AI.Cortex/Cognition/Intent, /src/BuildingBlocks/AI.MEAI/Decisions, /src/BuildingBlocks/AI.MEAI.Google, /src/BuildingBlocks/AI.MEAI.OpenAI`
- **Reference**: /docs/04-ArchitectureDecisionRecords/AI/adr-027-declarative-intent-triage-contracts-and-two-speed-decision-r.md, DL.01, BASE-04, BASE-07

## ✅ DoD (Definition of Done)
- [ ] Add In-Process Integration Tests and Live Wire Smoke for ADR-027 Two-Speed Intent & Decisions Pipeline
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み