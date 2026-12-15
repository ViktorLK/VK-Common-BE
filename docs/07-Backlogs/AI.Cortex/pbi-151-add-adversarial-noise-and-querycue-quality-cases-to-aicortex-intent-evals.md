---
id: '#151'
title: Add adversarial, noise, and QueryCue quality cases to AI.Cortex Intent Evals
module: AI.Cortex
category: task
parent: 
legacy_id: 
type: feature
priority: P2
status: todo
sprint: 
points: 
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-13
closed: 
refs:
  rules: []
  docs: []
commits: []
---
# Task: Add adversarial, noise, and QueryCue quality cases to AI.Cortex Intent Evals
**ID**: #151
**Target**: `test/EvalTests/VK.Blocks.AI.Cortex.EvalsTests/Cognition/Intent/Datasets/default-turn-intent-eval-v1.json`
**Ref**: N/A

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
Extend AI.Cortex Intent Eval dataset (default-turn-intent-eval-v1.json) with non-urgent P2 cases: (1) noise/adversarial inputs (ultra-short ambiguous inputs like '?' or '嗯', negative instructions like 'do not use tools'), and (2) Two-Speed QueryCue quality/keyword assertions.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `test/EvalTests/VK.Blocks.AI.Cortex.EvalsTests/Cognition/Intent/Datasets/default-turn-intent-eval-v1.json`
- **Reference**: N/A

## ✅ DoD (Definition of Done)
- [ ] Add adversarial, noise, and QueryCue quality cases to AI.Cortex Intent Evals
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み