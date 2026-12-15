---
id: '#153'
title: Audit optional Feature DI dependencies across BuildingBlocks (CS.07)
module: AI
category: debt
parent: 
legacy_id: 
type: debt
priority: P2
status: todo
sprint: 
points: 
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-15
closed: 
refs:
  rules:
  - CS.07
  - ARCH-05
  - BB.06
  - BASE-04
  docs: []
commits: []
---
# Task: Audit optional Feature DI dependencies across BuildingBlocks (CS.07)
**ID**: #153
**Target**: `src/BuildingBlocks/`
**Ref**: CS.07, ARCH-05, BB.06, BASE-04

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
Audit all BuildingBlocks (especially AI* modules) for hard constructor dependencies on contracts owned by optional or toggleable [VKFeature]s (IVKToggleableBlockOptions). Ensure each either relies on a Block-level NoOp fallback (ARCH-05) or uses an optional constructor parameter with `= null` (`IContract? service = null`) and explicit Options-aware handling per CS.07 / BASE-04. Also review redundant TimeProvider.System TryAdd calls in AI.AgentFramework and AI.MEAI.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `src/BuildingBlocks/`
- **Reference**: CS.07, ARCH-05, BB.06, BASE-04, OR.01
- **Audit Checklist (per revised `CS.07`)**:
  1. **Precedence**:
     - Multi-implementation / pipeline contracts → inject `IEnumerable<IContract>` (empty collection when unregistered, no `= null`).
     - Shared cross-module contracts → prefer Block-level `NoOp` fallback (`ARCH-05`).
     - Single optional Feature without `NoOp` → use optional constructor parameter `IContract? service = null` (`= null` required by Microsoft.Extensions.DependencyInjection).
  2. **Startup Fail-Fast (`IValidateOptions` / `ValidateOnStart`)**:
     - When an Option enables a feature whose optional dependency is missing, validate at startup (e.g., `IValidateOptions<T>`) instead of deferring failure to request time.
  3. **Security / Compliance Features (No Silent Fail-Open)**:
     - Privacy, Moderation, Injection, and other security/compliance features MUST NOT silently skip on `null`; enforce startup failure or explicit Options-driven block/warn behavior (`BASE-04`, `OR.01`).
  4. **Cleanup**:
     - Review redundant `TimeProvider.System` `TryAddSingleton` calls in `AI.AgentFramework` and `AI.MEAI`.
     - Review non-AI BuildingBlocks for implicit `Add*DefaultFeatures()` inside `RegisterBlockCustom` or cross-block `AddVK*Block(...)` calls (`ARCH-08`).

## ✅ DoD (Definition of Done)
- [ ] Audit optional Feature DI dependencies across BuildingBlocks (CS.07)
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み
