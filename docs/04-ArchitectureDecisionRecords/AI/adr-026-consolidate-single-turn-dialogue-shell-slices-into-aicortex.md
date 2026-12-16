# ADR 026: Consolidate Single-Turn Dialogue Shell Slices into AI.Cortex with Hierarchical Features

**Date**: 2026-12-09
**Status**: ✅ Accepted
**Deciders**: Architecture Team
**Technical Story**: AI

## 1. Context (背景)
現在、単一ターンの対話実行周辺を担う能力が `AI.Cortex`・`AI.Afferent`・`AI.Efferent`・`AI.Cognitive` の 4 つの独立パッケージへ物理分割されている。しかし、4 パッケージの `.csproj` 依存関係はいずれも `VK.Blocks.Core`・`VK.Blocks.AI`・`VK.Blocks.AI.Psyche`・`Microsoft.Extensions.*.Abstractions`（`AI.Cortex` のみ `VK.Blocks.Resilience` を追加）であり、固有のサードパーティ SDK 境界も独立デプロイ境界も存在しない。

また、以下の問題が顕在化している：
1. **パッケージ過分割 (`ARCH-04` 違反)**: 物理的な依存境界がないにもかかわらず 4 パッケージへ分割されており、ホスト側（例: `PersonaWeavePulsar`）の参照・DI 登録・マニフェスト管理・診断オフセット管理の認知負荷が高い。
2. **ステージ実行順序の分断**: 同一の単一ターン `VKPsycheContext` パイプライン（`Before` / `Middleware` / `After`）上で動作するにもかかわらず、4 パッケージが相互参照禁止のためマジックナンバー的な `Order` 値で間接同期している。
3. **責務の重複と未整理**: `AI.Cognitive` 内に `AI.AgentFramework` と重複する `Planning`、`AI.Probe` と重複する `Reflection`、および `AI.Synapse` の `OWN-CONN-HEALTH` と衝突するローカルサーキットブレーカーが残存している。また、`AI.Afferent` に置かれていた環境・センサー知覚（`Environment` / `IngressSensors`）は擬生拡張である `AI.Somatic` の責務に近い。

関連 ADR: [ADR-020 (Pure Isolation of Core Ports)](/docs/04-ArchitectureDecisionRecords/AI/adr-020-pure-isolation-of-vk-blocks-ai-core-ports.md), [ADR-023 (Agent Framework Boundaries)](/docs/04-ArchitectureDecisionRecords/AI/adr-023-agent-framework-boundaries-and-guardrails.md), [ADR-024 (Structured Output Seam and Cortex Bridge)](/docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md), [ADR-025 (Resilience Boundary)](/docs/04-ArchitectureDecisionRecords/AI/adr-025-resilience-boundary-raii-capacity-lease-and-options-consolid.md)

## 2. Decision (決定事項)
`ARCH-04`（Packaging Integrity）および `BB.06` / `BB.08`（Modular Feature Pattern / 暗黙的親プルアップ）に基づき、**単一ターンの対話シェル機能を `VK.Blocks.AI.Cortex` 1 パッケージへ統合**し、オンデマンド切替可能な **3 階層ハイブリッド Feature 構造**を採用する。

### 1. パッケージ統合範囲（`aiLib-v2` 整合）
- **`AI.Cortex` へ統合する単一ターン能力**:
  - 既存コア編排: `TurnOrchestration`, `SessionLifecycle`, `CorrelationContext`, `ComplianceErasure`
  - 旧 `AI.Afferent` 単一ターン入力・環境知覚境界: `AfferentText`, `AfferentAudio`, `AfferentGuardrails`, `AfferentTokenics`, `AfferentSensors`, `Environment`, `Situation`
  - 旧 `AI.Cognitive` 単一ターン高速認知（再設計版）: `Intent`, `Attention`, `Appraisal`（旧 `Projection` を収斂）
  - 旧 `AI.Efferent` 単一ターン出力境界: `EfferentText`, `EfferentAudio`, `EfferentGuardrails`, `OutputEffects`
- **他モジュールへ分離・廃止する能力**:
  - `AI.Cognitive` の `Planning` / `Reflection` およびローカルサーキットブレーカー → 廃止（多ステップ自律実行は `AI.AgentFramework`、オフライン品質評価は `AI.Probe`、接続ヘルスは `AI.Synapse` が唯一所有）
  - 併せて未実装・重複する `AI.RAG` は `AI.Corpus` へ吸収する方針を明記（別タスクで実施）

### 2. 3 階層ハイブリッド Feature 構造（`BB.06` / `BB.08` / `VKFeatureGenerator` 準拠）
ルート直下に全スライスを平展開するのではなく、**コア 4 スライス（2 階層）＋ 3 つのドメイン親 Feature（3 階層: `Afferent` / `Cognition` / `Efferent`）**で構成する（`VK.Blocks.AI` の `Guardrails -> Content/Injection/Privacy`・`Audio -> Speech/Transcription` と同一の SG パターン）：

```text
src/BuildingBlocks/AI.Cortex/
├── Common/                     # VKCortexPipelineScheduler（統一順序）、Builder Override 拡張、共通 Diagnostics/Errors
├── TurnOrchestration/          # [VKFeature(typeof(VKAICortexBlock))] — ARCH-10 準拠の純粋調整器を維持
├── SessionLifecycle/           # [VKFeature(typeof(VKAICortexBlock))]
├── CorrelationContext/         # [VKFeature(typeof(VKAICortexBlock))]
├── ComplianceErasure/          # [VKFeature(typeof(VKAICortexBlock))]
├── Afferent/                   # [VKFeature(typeof(VKAICortexBlock))] 親スイッチ (VKAfferentOptions.Enabled)
│   ├── AfferentText/           # [VKFeature(typeof(AfferentFeature), SectionName = "Text")]
│   ├── AfferentAudio/          # [VKFeature(typeof(AfferentFeature), SectionName = "Audio", RegisterByDefault = false)]
│   ├── AfferentGuardrails/     # [VKFeature(typeof(AfferentFeature), SectionName = "Guardrails")]
│   ├── AfferentTokenics/       # [VKFeature(typeof(AfferentFeature), SectionName = "Tokenics")]
│   ├── AfferentSensors/        # [VKFeature(typeof(AfferentFeature), SectionName = "Sensors", RegisterByDefault = false)]
│   ├── Environment/            # [VKFeature(typeof(AfferentFeature), RegisterByDefault = false)]
│   └── Situation/              # [VKFeature(typeof(AfferentFeature), RegisterByDefault = false)]
├── Cognition/                  # [VKFeature(typeof(VKAICortexBlock))] 親スイッチ (VKCognitionOptions.Enabled)
│   ├── Intent/                 # [VKFeature(typeof(CognitionFeature))] — Host が Psyche 前段でも直接呼出可能
│   ├── Attention/              # [VKFeature(typeof(CognitionFeature), RegisterByDefault = false)]
│   └── Appraisal/              # [VKFeature(typeof(CognitionFeature), RegisterByDefault = false)]
└── Efferent/                   # [VKFeature(typeof(VKAICortexBlock))] 親スイッチ (VKEfferentOptions.Enabled)
    ├── EfferentText/           # [VKFeature(typeof(EfferentFeature), SectionName = "Text")]
    ├── EfferentAudio/          # [VKFeature(typeof(EfferentFeature), SectionName = "Audio", RegisterByDefault = false)]
    ├── EfferentGuardrails/     # [VKFeature(typeof(EfferentFeature), SectionName = "Guardrails")]
    └── OutputEffects/          # [VKFeature(typeof(EfferentFeature))]
```

### 3. `VKFeatureGenerator` の制約に対する命名規約
- `FeatureExtensionsEmitter` は全ての Feature クラス・Options・`AddVK{FeatureName}()` をフラットなルート名前空間 `VK.Blocks.AI.Cortex` および `IVKAICortexBuilder` に出力する。
- したがって、`Afferent` / `Efferent` 間で対称となる子スライス（`Text`, `Audio`, `Guardrails`）および方向固有の入力スライス（`Tokenics`, `Sensors`）は型名・メソッド名の衝突を防ぐため **`AfferentTextFeature` / `EfferentTextFeature`**（Options: `VKAfferentTextOptions` / `VKEfferentTextOptions`、Builder: `AddVKAfferentText()` / `AddVKEfferentText()`）のように `Afferent*` / `Efferent*` 接頭辞で統一し、設定セクション名のみ `[VKFeature(..., SectionName = "Text")]` で `VKBlocks:AI:Cortex:Afferent:Text` のように簡潔化する。
- 名前が一意な子スライス（`Environment`, `Situation`, `Intent`, `Attention`, `Appraisal`, `OutputEffects`）は冗長な接頭辞を付けない。

### 4. `ARCH-10` および `Intent` 境界の維持
- `ARCH-10`（Orchestration Purity）はパッケージ全体ではなく **`TurnOrchestration` 調整器（`DefaultChatTurnOrchestrator`）の純粋性**として厳格に維持する。調整器はガードレール・意図分類・ペーシングのアルゴリズムを一切内包せず、各 Feature Slice のパイプラインステージ／サービスに委譲する。
- `Cognition/Intent`（`IVKIntentRouter`）は `VKPsycheContext` に依存しない独立サービスとし、ホストが `VKChatTurnRequest` 組立前に直接呼び出して Persona・RoutingProfile・応答スキップを判定できる契約を提供する。`VectorSearch` 側の `QueryRewrite / HyDE` とは役割を分離し、`Intent` は単一パス分診の副産物として軽量な `QueryCue` のみを出力する。

## 3. Alternatives Considered (代替案の検討)
### Option 1: 現行の 4 パッケージ分離（`AI.Cortex` / `AI.Afferent` / `AI.Efferent` / `AI.Cognitive`）を維持
- **Approach**: 各パッケージの責務境界と manifest を個別に整備し、4 パッケージのまま運用を継続する。
- **Rejected Reason**: 4 パッケージは同一の依存グラフ（`Core` + `AI` + `AI.Psyche`）と同一の単一ターンライフサイクルを共有しており、`ARCH-04` に照らして過剰分割となる。ステージ順序の跨パッケージ調整コストとホスト側の DI 登録負荷が永続的に残る。

### Option 2: `AI.Cortex` へ統合しつつ全 15 スライスを 2 階層で完全平展開する
- **Approach**: `Ingress` / `Cognition` / `Egress` の親 Feature を置かず、`AI.Cortex/` ルート直下に 15 個の Feature フォルダと 15 個のフラットな設定セクションを並べる。
- **Rejected Reason**: ルート直下に `Common/` を含む 16 フォルダが並列し見通しが悪化する。また、`Ingress` 一括無効化や `Cognition`（LLM 追加呼び出し群）一括無効化といったドメイン単位のマスタースイッチ（`BB.08` の親トグル伝播）および OpenTelemetry の階層タグ付けの恩恵を失う。

### Option 3: `AI.Cognitive` のみ `AI.Psyche` 非依存の独立純粋パッケージとして残し、`Afferent` / `Efferent` だけ統合する
- **Approach**: `AI.Eidos` と同様に `AI.Cognitive` を `AI.Psyche` から完全分離して独立パッケージ化する。
- **Rejected Reason**: 現状の主要コンシューマは対話ホスト（既に `AI.Psyche` と `AI.Cortex` を参照）であり、`AI.Psyche` 自体も外部 SDK ゼロの軽量純粋メモリランタイムである。単一スライス（`Intent`）の非対話再利用のみのために独立アセンブリと管理コストを維持するのは `BASE-06`（YAGNI）に反する。将来的に明確な非対話コンシューマが出現した時点で再分割を検討すればよい。

## 4. Consequences & Mitigation (結果と緩和策)
- **Positive**:
  - AI 系の単一ターン実行パッケージが 4 つから `AI.Cortex` 1 つへ収斂し、ホスト側の参照・DI 登録・学習コストが大幅に低下する（`ARCH-04` 準拠）。
  - 単一の `VKCortexPipelineScheduler` により、`Ingress` → `Intent` → `Echo/Corpus/Engram` → `Attention/Appraisal` → `StructuredOutput` → `Weaving` → `LLM` → `Egress` の実行順序をコンパイル時に決定論的に管理できる。
  - 親 Feature（`Ingress` / `Cognition` / `Egress`）の `Enabled` フラグにより、入力・認知・出力の各層を 1 スイッチで安全に遮断でき、`BB.08` の暗黙的親プルアップも Source Generator で自動保証される。
- **Negative**:
  - `AI.Afferent`・`AI.Efferent`・`AI.Cognitive` からのファイル移設、名前空間統一（`VK.Blocks.AI.Cortex`）、診断オフセット再配置、`ownership-map.md` およびホスト（`PersonaWeavePulsar`）の参照更新という一時的な移行コストが発生する。
  - `AI.Cortex` 単一の `module-manifest.md` には `MAN-011` の上限（`Public Surface <= 5 行`, `Defaults <= 3 行`, `Invariants <= 15 ルール`）が適用されるため、詳細仕様を `/docs/03-Architecture/AI.Cortex/` へ分離管理する必要がある。
  - 非対話サービスが `IVKIntentRouter` のみを利用する場合、軽量ではあるが `AI.Psyche` を推移参照することになる。
- **Mitigation**:
  - 移行は段階的スライスで実施する：① 本 ADR 承認と `ownership-map.md` / `AI.Cortex` manifest 更新 → ② 新設計の `Cognition`（`Intent` / `Attention` / `Appraisal`）を `AI.Cortex` に実装 → ③ 既存の工業化済み `Ingress`（`AI.Afferent`）と `Egress`（`AI.Efferent`）を並行移設 → ④ ホスト切替と旧 3 パッケージ撤去。
  - `AI.Cortex/.prompts/module-manifest.md` は `BASE-12` に従い原則レベルで 15 不変条件以内に収め、スライス別の詳細不変条件は `/docs/03-Architecture/AI.Cortex/README.md` に記録する。

## 5. Implementation & Security (実装詳細とセキュリティ考察)
- **DI 登録順序 (`BB.03` / `BB.06` / `BB.08`)**:
  - 親 Feature（`IngressFeature`, `CognitionFeature`, `EgressFeature`）は軽量なハブとして `IVKToggleableBlockOptions` を持ち、子 Feature の `Register` 呼び出し時に SG 自動生成コードで親を暗黙プルアップする。
  - 既定登録（`AddVKAICortexDefaultFeatures()`）で全重量級 LLM 認知機能が無条件に有効化されないよう、`Attention`・`Appraisal`・`IngressAudio`・`EgressAudio` 等のコスト／モダリティ依存スライスは `RegisterByDefault = false` とし、明示的オプトインとする（`BASE-04`, `AP.06`）。
- **実行時安全性とセキュリティ (`CS.01`, `OR.01`, `FS-12`)**:
  - すべての入出力ガードレールは `BlockOnViolation = true` 時に Fail-Closed とし、`IngressTokenics` はトークン計数前に `MaxInputCharacters` でハード上限を適用する。
  - `Cognition/Intent` は `AI.Synapse` の `OWN-CONN-HEALTH` と重複するローカルサーキットブレーカーを持たず、`TimeProvider` ベースの単一呼び出し SLA タイムアウトと決定論的ヒューリスティック降格のみを提供する。
  - 構造化 LLM 呼び出し（`Intent`, `Appraisal`）はすべて `VK.Blocks.AI` の `IVKStructuredOutputProcessor` シーム経由で実行し、`AI.Eidos` への直接参照禁止（`ARCH-01`）を維持する。
  - すべてのステージは `context.IsWeaveOnly || context.IsSandbox` 時に副作用をスキップし、`DefaultIntentPipelineStage` はホストが前段で計算済みの `VKIntentContext` が `context.State` に存在する場合は再実行をスキップする（二重課金防止）。
  - 生のユーザー入力、PII、生モデル応答、音声ストリームはメトリクスおよび `[LoggerMessage]` ログから全面除外する（`OR.01`, `AIB-08`）。
