# ADR 027: Declarative Intent Triage Contracts and Two-Speed Decision Routing

**Date**: 2026-12-10
**Status**: ✅ Accepted
**Deciders**: Architecture Team
**Technical Story**: AI

## 1. Context (背景)
[ADR-020](/docs/04-ArchitectureDecisionRecords/AI/adr-020-pure-isolation-of-vk-blocks-ai-core-ports.md)、[ADR-024](/docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md)、および [ADR-026](/docs/04-ArchitectureDecisionRecords/AI/adr-026-consolidate-single-turn-dialogue-shell-slices-into-aicortex.md) により、単一ターン対話の高速意味認知（`Cognition/Intent`）は `VK.Blocks.AI.Cortex` へ集約された。しかし、汎用フレームワークとして多様なホストアプリケーションの意図分診を支える上で、以下の設計課題が顕在化している：

1. **固定 DTO へのドメイン属性混入 (`ARCH-03`, `BASE-06`)**: 汎用モデルに特定ドメイン向けの分類列挙・感情強度・トピック文字列を固定定義すると、不要な出力トークン増加と用途過適合を招く。また、モデル出力フィールドと実行メタデータ（`Confidence`, `Source`, `SchemaVersion`）が同一レコードに混在すると、構造化出力スキーマへ不要プロパティが漏出する。
2. **DTO スキーマと分診プロンプトの乖離 (`BASE-01`)**: C# の DTO 定義とモノリシックなシステムプロンプト文字列が分離されているため、フィールド追加・変更時に分類基準や閾値がドリフトしやすい。
3. **閉集合判定に対する生成式 LLM の過剰コスト**: 応答要否（Yes/No）、有限選択肢ルーティング（Choice）、段階スコアリング（Score）といった閉集合判定まで常にトークン逐次生成＋JSON パースで実行すると、レイテンシと失敗コストが高い。一方で、検索クエリ書換え（`QueryCue`）等の自由記述生成は必要なターンに限定して条件付き実行すべきである。
4. **実行時リフレクションとモジュール所有権の境界 (`DNA-02`, `OWN-CONTEXT-RESOLUTION`, `AP.07`)**: 属性解析を実行時リフレクションで行うとコンパイル時検証とゼロアロケーション原則に反する。また、業務固有エンティティ解決（ドメイン列挙から `VKPersonaId` への写像等）や永続化判断を `AI.Cortex` に持ち込むと、`Host` 所有境界を侵害する。

## 2. Decision (決定事項)
`AI.Cortex` の意図分診（`OWN-INTENT-CLASSIFY`）において、**Source Generator 駆動の宣言的意図契約（Declarative Intent Contract）**と、**閉集合高速判定＋条件付き生成の二段ルーティング（Two-Speed Decision Routing）**を採用する。

### 1. 宣言的意図契約と汎用プリセットの分離 (`BASE-01`, `ARCH-05`)
- ホストは業務固有の意図分類モデル `TIntent` を `sealed record` として定義し、各プロパティに宣言的属性で質問種別・分類指示・信頼度下限・基盤ロール・条件式を直接記述する（スキーマとプロンプトの単一事実源化）：
  - `[VKIntentContract]`：契約マーカー（Source Generator 対象）。`IVKIntentContract<TSelf>` により `static abstract TSelf Default { get; }`（Fail-Open 既定値）をコンパイル時強制する。
  - `[VKIntentQuestion(VKIntentKind.YesNo | Choice | Score, Role = ..., MinConfidence = ..., Instructions = ...)]`：閉集合判定フィールド。`Choice` 用列挙値には `[VKIntentChoice("...")]` で選択肢説明を付与する。
  - `[VKIntentGenerate(Role = ..., When = nameof(BoolFlag), Instructions = ...)]`：条件付き生成フィールド。指定ブール条件（および応答ゲート通過）を満たす場合のみ生成式パスを実行する。
- ライブラリ既定の汎用プリセット `VKDefaultTurnIntent`（最小セット：`ShouldReply`, `NeedsRecall`, `NeedsTool`, `QueryCue`）を共置し、独自 DTO を持たないホストには開箱即用の標準分診を提供する。業務固有の分類語彙（感情・ドメイン固有ロール等）は汎用プリセットから排除する。

### 2. 純粋ペイロードと実行メタデータの分離 (`VKIntentResult<TIntent>`)
- `TIntent` にはモデルが判定・生成すべき意図フィールドのみを持たせ、運用メタデータ（`Value`, `FieldConfidences`, `Source`, `UsedFallback`, `ElapsedMs`）は外側のエンベロープ `VKIntentResult<TIntent>` に分離する。

### 3. Roslyn Source Generator によるコンパイル時計画生成と静的検証 (`DNA-02`, `BASE-03`)
- 起動時・実行時のリフレクションを禁止し、`[VKIntentContract]` からコンパイル時に `IVKIntentPlan<TIntent>`（静的質問定義表・条件付き生成表・リフレクションレス代入器）を生成する。
- Role とプロパティ型の不整合（例：`ReplyGate` の非 `bool` 付与）、`When` 参照先の不在または非 `bool` 型、`Choice` 列挙における `[VKIntentChoice]` 欠落は、実行時ではなく **Roslyn コンパイルエラー**として検出する。

### 4. 二段実行モデル・逐次信頼度判定・ターン予算配分 (`OWN-TURN-TIME`, `BASE-04`, `CTX-09`)
- **Ingress 決定的前処理との連携**: `Ingress` の決定的ルール／明示コマンドで既に確定したロールは事前解決済みとして扱い、Intent ステージでは未確定の曖昧項目のみを評価する（完全事前解決済みターンは再実行スキップ、`CTX-10`）。
- **ターン残余予算の比例配分 (`BudgetShare`)**: 固定タイムアウト上限に加え、ターン総デッドライン（`OWN-TURN-TIME`）の残余時間から `min(MaxTimeout, remainingDeadline * BudgetShare)` を `TimeProvider` で切り出し、SLA 超過時は安全にフォールバックする。
- **二段実行と明示的戦略交渉**:
  - **高速判定段（Decisions パス）**: 閉集合質問（`YesNo`/`Choice`/`Score`）を一括して `VK.Blocks.AI` の抽象ポート `IVKDecisionEngine` へ送出する。モデルの `Catalog` 三値能力（`Decisions: Supported | Unsupported | Unknown`）を参照し、非対応モデルでサイレント切替せず、明示設定（`Strategy` / 任意の `EscalateTo`）に従う（`BASE-04`）。
  - **条件付き生成段（Eidos シーム）**: `[VKIntentGenerate]` は `When` 条件成立かつ応答ゲート通過時のみ `IVKStructuredOutputProcessor`（[ADR-024](/docs/04-ArchitectureDecisionRecords/AI/adr-024-structured-output-seam-and-cortex-bridge.md)）経由で実行する。
- **フィールド単位の信頼度フォールバック**: 各フィールドの信頼度が `MinConfidence` 未満の場合、オブジェクト全体ではなく**該当フィールドのみ**を `TIntent.Default` へフォールバック（または明示設定時に上位戦略へエスカレーション）する。

### 5. モジュール境界・短絡セマンティクス・DI 登録規約 (`ARCH-01`, `ARCH-09`, `AP.07`, `BB.05`)
- **基盤ロール限定 (`OWN-CONTEXT-RESOLUTION` 保護)**: `AI.Cortex` が自動解釈する `VKIntentRole` は汎用基盤ロール（`ReplyGate`, `RecallGate`, `ToolGate`, `QueryCue`, `RoutingProfile`）に限定する。業務固有列挙からエンティティ ID（Persona・テナント方針等）への写像および業務既定値の解決は `Host` が Pre-Turn 呼び出しまたは明示拡張ポイント経由で行う。
- **応答ゲート短絡と永続化の非侵襲性 (`AP.07`)**: 現行 `VKPsycheContext.Complete()` は LLM 呼び出しと同時に `After` ステージ（履歴保存を含む）もスキップする。応答スキップ時にユーザー発話のみ永続化したい場合は、`AI.Cortex` に暗黙の保存判断を持たせず、`Host` 側が Pre-Turn で `IVKIntentRouter` を評価し、`ReplyGate == false` 時にターン処理へ進まずユーザー発話のみを保存する設計（Scheme A）を標準とする。
- **不変 Options とビルダー登録 (`BB.05`, `BB.06`)**: 登録は `IVKAICortexBuilder` の `AddVKIntent<TIntent>(Func<VKIntentOptions, VKIntentOptions>? transform = null)` と不変 `sealed record` 変換で統一し、各プロバイダの Decisions ネイティブ実装は薄サブパッケージ（`AI.MEAI.{Provider}`）へ隔離する。

## 3. Alternatives Considered (代替案の検討)
### Option 1: 固定の汎用 `VKIntentContext` に業務属性を追加し、モノリシックな System Prompt 文字列で運用し続ける
- **Approach**: 単一の固定レコードに分類列挙・感情・トピック等を網羅し、設定文字列のシステムプロンプトで抽出を指示する。
- **Rejected Reason**: 汎用ライブラリへ特定ドメイン概念が侵食し（`BASE-06`）、不要な出力トークンを常時消費する。また、DTO とプロンプト文字列の二重管理によるドリフトと、実行メタデータのスキーマ混入が解消できない。

### Option 2: 起動時または実行時のリフレクションで DTO 属性を走査し、分診計画を構築する
- **Approach**: `System.Reflection` によりカスタム属性とプロパティアクセサを動的構築して `IValidateOptions` で検証する。
- **Rejected Reason**: プロジェクトのゼロリフレクション原則（`DNA-02`）およびコンパイル時検証優先（`BASE-03`）に反する。型不整合や `When` 参照ミスをビルド時ではなく起動時まで遅延させてしまう。

### Option 3: すべての意図フィールドを常に単一の生成式 Structured Output 呼び出しで一括取得する
- **Approach**: Decisions ポートを導入せず、二値ゲート・選択肢分類・検索クエリ書換えをすべて 1 回の生成式 LLM＋Eidos 呼び出しに統合する。
- **Rejected Reason**: 検索不要な雑談ターンでも生成式オーバーヘッドが発生し、二値／有限選択肢に対する較正済み確率に基づくフィールド単位の閾値制御が行いにくい。将来の低遅延 Decisions API を活かせなくなる。

## 4. Consequences & Mitigation (結果と緩和策)
- **Positive**:
  - DTO 属性がスキーマ・指示・選択肢・信頼度閾値の単一事実源となり、プロンプトドリフトとグルーコードが大幅に削減される。
  - Source Generator による静的検証とゼロリフレクション実行により、型安全性とホットパス性能を両立できる（`BASE-03`, `DNA-02`）。
  - 閉集合判定（Decisions）と条件付き生成（Eidos）の分離により、非検索ターンのレイテンシとトークンコストを削減しつつ、Host の DTO 定義をプロバイダ戦略から完全に切り離せる。
  - `VKIntentResult<TIntent>` 分離とフィールド単位 Fail-Open により、誤判定による発話ロスト等の業務影響を最小化できる。
- **Negative**:
  - `VK.Tools.SourceGenerators` に `[VKIntentContract]` 用ジェネレータおよびアナライザ診断の実装・保守コストが増える。
  - `VK.Blocks.AI`（`IVKDecisionEngine`・`Catalog` 三値能力）、`AI.Synapse`（能力ベースルーティング）、および `AI.MEAI.{Provider}` の複数パッケージに跨る段階的改修が必要になる。
- **Mitigation**:
  - 実装は 2 段階で進める（`BASE-06` 準拠）：
    - **Phase 1（既存 Eidos シーム上で完結）**: `[VKIntentContract]` / `[VKIntentQuestion]` / `[VKIntentGenerate]` / `[VKIntentChoice]`、`VKIntentResult<TIntent>`、SG 計画生成、`When` 条件付き生成、フィールド別信頼度・`BudgetShare`、および最小プリセット `VKDefaultTurnIntent` を `AI.Cortex` + `SourceGenerators` に導入（既存の `StructuredOutput` 戦略で稼働）。
    - **Phase 2（Decisions API 対応プロバイダ導入時）**: `VK.Blocks.AI` に `IVKDecisionEngine` と `Catalog` の `Decisions` 三値能力を追加し、`AI.MEAI.{Provider}` 実装と `AI.Synapse` 能力ルーティングを接続。Host 側の `TIntent` 定義は変更ゼロのまま `Strategy = VKIntentStrategy.Decisions` へ切替可能とする。

## 5. Implementation & Security (実装詳細とセキュリティ考察)
- **パッケージ依存と分離 (`ARCH-01`, `ARCH-02`)**:
  - `VK.Blocks.AI`：`IVKDecisionEngine` ポートと `Catalog` の `Decisions` 三値能力定義（Phase 2）、および既存の `IVKStructuredOutputProcessor` シーム。
  - `VK.Blocks.AI.MEAI.{Provider}`：各ベンダー固有の Decisions API ワイヤ変換実装（Phase 2）。
  - `VK.Blocks.AI.Synapse`：`Decisions == Supported` フィルタ対応の高速接続選定と接続ヘルス／サーキット管理（`OWN-ROUTE`, `OWN-CONN-HEALTH`）。
  - `VK.Blocks.AI.Cortex`：`Cognition/Intent` での予算配分、事前解決チェック、戦略実行、フィールド単位信頼度判定、および基盤ロール適用。`AI.Eidos` やベンダー SDK への直接参照は引き続き禁止。
- **実行時安全性とプライバシー (`CTX-08`, `CTX-09`, `CTX-10`, `OR.01`, `FS-12`)**:
  - Intent 評価は完全無状態とし、関係性・記憶・ペルソナの永続状態を直接更新しない（`CTX-08`）。
  - ローカルサーキットブレーカーは保持せず、`TimeProvider` ベースの単一呼び出し SLA タイムアウト（`BudgetShare` 制約付き）とフィールド単位 Fail-Open フォールバックのみを行う（`CTX-09`）。
  - `WeaveOnly` / `Sandbox` ターンおよび事前解決済みターンでは外部モデル呼び出しをスキップし、二重課金と副作用を防止する（`CTX-10`）。
  - OpenTelemetry (`ActivitySource` / `Meter`)・`[LoggerMessage]`・監査（`AI.Vestige` の Metadata 階層）には、使用戦略・信頼度・フォールバック有無・所要時間のみを記録し、生ユーザー入力・PII・生モデル応答を一切出力しない（`OR.01`, `CTX-10`）。
  - 共有コンテキスト入力（直近ターン＋現在発話）は `OWN-TOKEN-COUNT`（`Tokenics`）経由で有界ウィンドウへ裁断し、プロンプト肥大化とトークン枯渇を防止する。
