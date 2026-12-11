---
id: '#147'
title: Standardize AddVKBlock Default vs Opt-In Feature Registration and IntelliSense Discoverability
module: Core
category: story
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
  - BASE-03
  - BASE-04
  - ARCH-08
  - BB.03
  - BB.06
  - BB.08
  docs:
  - /docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md
commits: []
---
# Task: Standardize AddVKBlock Default vs Opt-In Feature Registration and IntelliSense Discoverability
**ID**: #147
**Target**: `src/BuildingBlocks/Core/Attributes/VKFeatureAttribute.cs, src/Tools/SourceGenerators/DependencyInjection/Emitters/`
**Ref**: BASE-03,BASE-04,ARCH-08,BB.03,BB.06,BB.08,/docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md

## 📝 Description
### 1. Problem / Context
`AddVK{Block}Block()` と `AddVK{Block}DefaultFeatures()` の挙動がモジュール間で不統一であり、`RegisterByDefault = false` の Opt-in Feature（例: `AI.Cortex` の `Attention`/`Appraisal`、`AI.Eidos` の `PromptJson`）が増えたことで、開発者から見て以下が不透明になっている：
1. `AddVK{Block}Block()` 呼び出し時に何が自動登録され、何を手動 `.AddVK{Feature}()` する必要があるのか IDE 上で一目で分からない。
2. ブロックごとに `RegisterBlockCustom` が `AddVK*DefaultFeatures()` を呼ぶもの（`AI.Cortex`, `AI.Psyche`, `AI.Eidos`）と呼び出さないもの（`AI`）が混在している。
3. `appsettings.json` で Opt-in Feature の `Enabled: true` を設定しても、対応する `.AddVK{Feature}()` を呼び忘れた場合にサイレント無視されるリスクがある（`BASE-04`, `AP.06`）。

### 2. Proposed Changes
1. **Feature メタデータ拡張 (`Core`)**: `VKFeatureAttribute` に Opt-in 理由（例: `OptInReason`）や登録ティア（Core Default vs Opt-In）を明示できるメタデータを追加（既存 `RegisterByDefault` と後方互換）。
2. **SG による自己文書化 IntelliSense XML 生成 (`SourceGenerators`)**: `BlockExtensionsEmitter` および `FeatureExtensionsEmitter` を改修し、`AddVK{Block}Block()` と `AddVK{Block}DefaultFeatures()` の生成 XML `<summary>` / `<remarks>` に以下を自動列挙する：
   - Default で自動登録される Feature 一覧
   - `RegisterByDefault = false` で手動 `.AddVK{Feature}()` が必要な Opt-in Feature 一覧と理由
3. **全ブロックの登録規約統一 (`BB.03` / `BB.06`)**: `AddVK{Block}Block()` の既定登録ポリシー（最小・低コスト Core Feature のみ既定登録、コスト／モダリティ依存 Feature は Opt-in）をガイドラインおよび ADR として確定する。
4. **起動時設定ドリフト検知**: `IConfiguration` 上で `Enabled = true` になっているにもかかわらず DI 未登録（Marker 不在）の Opt-in Feature がある場合、起動時に明確な警告または診断メッセージを出力する仕組みを検討・実装する。

### 3. Acceptance Criteria (DoD)
- [ ] `BlockExtensionsEmitter` / `FeatureExtensionsEmitter` が Default Feature 一覧と Opt-in Feature 一覧を XML ドキュメントコメントとして自動生成する。
- [ ] `VKFeatureAttribute` に Opt-in 理由またはティア分類メタデータを追加し、既存 `RegisterByDefault = false` と互換維持する。
- [ ] 既定登録と手動 Opt-in の判断基準を ADR (`DL.03`) および `BB.06` 仕様へ反映する。
- [ ] `IConfiguration` で有効化された未登録 Opt-in Feature の検知方針（起動時 Warning / Validator）を実装する。
- [ ] `dotnet build -warnaserror` および全影響ブロックのビルド通過を確認する。

## ✅ DoD (Definition of Done)
- [ ] Standardize AddVKBlock Default vs Opt-In Feature Registration and IntelliSense Discoverability
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み