---
id: '#148'
title: Audit, Consolidate, and Supplement All Architecture Decision Records (ADRs)
module: Core
category: story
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
ready: true
estimate: 
created: 2026-12-10
closed: 
refs:
  rules:
  - BASE-11
  - DL.03
  - PS.02
  docs:
  - /docs/00-Blueprints/04-AdrBlueprint.md
  - /docs/03-Architecture/AI/ownership-map.md
commits: []
---
# Task: Audit, Consolidate, and Supplement All Architecture Decision Records (ADRs)
**ID**: #148
**Target**: `docs/04-ArchitectureDecisionRecords/`
**Ref**: BASE-11,DL.03,PS.02,/docs/00-Blueprints/04-AdrBlueprint.md,/docs/03-Architecture/AI/ownership-map.md

## 📝 Description
### 1. Problem / Context
`docs/04-ArchitectureDecisionRecords/` 配下の ADR 群において、ディレクトリ粒度・命名規約・参照整合性に以下の不統一と欠落が蓄積している：
1. **配置粒度の不統一**: `AI/` に横断 ADR（`ADR-020`〜`ADR-027`）が集約される一方、`AI.Afferent` / `AI.Corpus` / `AI.Engram` / `AI.Psyche` / `AI.Synapse` には個別フォルダが存在し、`AI.Cortex` / `AI.MEAI` / `AI.AgentFramework` 等には専用フォルダが存在しない（`AI.Eidos` は `adr-*.md` 0 件）。
2. **命名規約の混在**: 標準の `adr-{NNN}-{slug}.md` 形式と、`AI.Synapse/ADR-SYN-01-*.md` のような独自接頭辞形式が混在している。
3. **未作成・参照切れ ADR**: `docs/03-Architecture/AI/ownership-map.md` 等で引用されている `ADR-CTX-01`〜`ADR-CTX-04` 等の ADR 実体が存在せず、トレーサビリティ（`PS.02`）が途切れている。
4. **廃止・統合済みモジュールの旧 ADR 棚卸し不足**: `AI.SemanticKernel`（`ADR-019` で置換）や `AI.Afferent`（`ADR-026` で統合予定）など、旧設計 ADR の `Superseded` マーキングと相互リンク整備が完了していない。

### 2. Proposed Changes
1. **ADR 配置・命名ルール確定**: 横断 ADR（親ピラー `AI/` 等）と単一モジュール ADR（`AI.Cortex/` 等）の配置基準、および `adr-{NNN}-{slug}.md` 命名規約を明文化する。
2. **欠落モジュールの ADR 補完**: `AI.Cortex`（ターン編排・デッドライン・セッション境界・相関伝播等、`ownership-map.md` 引用分を含む）、`AI.Eidos`、`AI.MEAI`、`AI.AgentFramework` 等の不足 ADR を棚卸し・補完する。
3. **命名統一と Superseded 整理**: `ADR-SYN-01` 等の異形式ファイル名を正規化し、廃止・統合済みモジュール（`AI.SemanticKernel`, `AI.Afferent` 等）の ADR ステータスを `Superseded` へ更新・リンク付与する。
4. **全索引 (`README.md`) とリンク再同期**: 各モジュールおよびルート `docs/04-ArchitectureDecisionRecords/README.md` の件数・ステータス・リポジトリルート相対リンク（`BASE-11`）を全件再検証する。

### 3. Acceptance Criteria (DoD)
- [ ] 全 BuildingBlocks に対する ADR 配置基準（親ピラー vs サブモジュール）とファイル命名規約が統一されている。
- [ ] `ownership-map.md` および各 `module-manifest.md` から参照されている全 ADR ID に実体ファイルが存在し、リンク切れがゼロである。
- [ ] `AI.Cortex` / `AI.Eidos` / `AI.MEAI` / `AI.AgentFramework` 等の不足 ADR が補完されている。
- [ ] 廃止・置換済み ADR がすべて `Superseded` として後継 ADR へ相互リンクされている。
- [ ] 全ディレクトリの `README.md` 索引と `BASE-11` ルート相対リンク規約が最新状態に同期されている。

## ✅ DoD (Definition of Done)
- [ ] Audit, Consolidate, and Supplement All Architecture Decision Records (ADRs)
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み