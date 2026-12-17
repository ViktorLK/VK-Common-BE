# AI Ownership Map

AI 系 BuildingBlocks における **能力 (Capability) → 唯一の所有モジュール** の対応表です。
各 `module-manifest.md` の `## 1. Ownership` は本表の行 ID を参照し、`vk_be_manifest_lint` が整合性を検証します。

## 規約

- **1 行 = 1 Owner**。共同所有は禁止。争点がある場合は行を分割する。
- **ID は不変**。lint 有効化後に廃止する場合は Capability 先頭に `[Retired]` を付けて行を残す（再採番禁止）。本版はフリーズ前のため ID の改廃を許容する。
- **Capability は原則で記述**し、型名・メソッド名を書かない（BASE-12）。
- **Owner の値**:
  - BuildingBlocks のディレクトリ名（例: `AI.Synapse`、`VectorSearch`）。
  - `Host` — ホストアプリケーション責務（lint は所有検証をスキップ）。
  - `TBD` — 未解決（lint エラー）。
- **Status の値**:
  - `Confirmed` — manifest 間・コード確認で矛盾なし。
  - `Provisional` — 暫定 Owner。境界の最終確認待ち。
  - `Disputed` — 複数モジュールが所有を主張している。解消まで lint 警告。
- **Notes の記法**（先頭に置く。複数ある場合は `;` 区切り）:
  - `Port:` — Host 行で、接続先ポートを定義するモジュール。
  - `Excludes:` — 所有してはならないモジュール（禁止側）。
  - `Ref:` — 出典（manifest 節・ADR）。
  - それ以外は境界・委譲先・未作成モジュールの注記。変更履歴は本表に書かない。

## Resilience Layering（障害対応の層別分担）

リトライ・タイムアウト・サーキットは機構（`Resilience` ライブラリ）を共有するが、**ポリシーの所有者は層ごとに 1 つ**とする。

| Layer | 責務 | Owner | 禁止事項 |
| :--- | :--- | :--- | :--- |
| 単一プロバイダ呼び出し | リトライ（指数バックオフ + ジッタ）、試行ごとのタイムアウト（`OWN-TRANSPORT-RESILIENCE`） | AI.MEAI | サーキット状態・クールダウンを持たない |
| 候補接続間フェイルオーバー実行 | 候補接続リストに沿ったフェイルオーバー試行ループ実行・出力コミット後の切替禁止（`OWN-FAILOVER-EXECUTION`） | AI.MEAI | ルーティング／フェイルオーバー方針決定や接続健康状態を持たない |
| 接続（方針・健康状態） | 接続単位のサーキット状態・クールダウン（`OWN-CONN-HEALTH`）、ルーティング／フェイルオーバー方針・アフィニティ（`OWN-ROUTE`） | AI.Synapse | 呼び出し内リトライやフェイルオーバー実行ループを持たない |
| ターン | ターン総デッドライン（キャンセル伝播） | AI.Cortex | ターン全体の再実行、独自サーキットを持たない |
| Host 側ストア（DB 等） | 各ストア固有の Resilience | Host | — |

**不変条件**

- リトライ回数 × 試行タイムアウト（バックオフ含む）は、ターンデッドライン以内に収める。
- 単一候補に対するトランスポートリトライ（`OWN-TRANSPORT-RESILIENCE`）が尽きた後、`AI.Synapse` が決定した候補リスト・切替方針（`OWN-ROUTE`）と接続健康状態（`OWN-CONN-HEALTH`）に基づき、`AI.MEAI` が候補接続間のフェイルオーバー実行ループ（`OWN-FAILOVER-EXECUTION`）を行う（出力コミット後の切替禁止）。
- ターン全体を再実行しない理由: ツール実行・履歴保存・記憶キュー投入などの副作用があり、再実行は二重課金と二重副作用を招く。
- Cortex に単一の「全局サーキット」を置かない理由: 1 プロバイダの障害でターン全体が遮断され、`AI.Synapse`（`OWN-ROUTE` / `OWN-CONN-HEALTH`）および `AI.MEAI`（`OWN-FAILOVER-EXECUTION`）による接続フェイルオーバが機能しなくなる。

## Ownership Rows

### Contracts & Catalog

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-PORT-CONTRACT | プロバイダ非依存の AI 実行・エージェント・構造化出力・ガバナンス接縫ポート契約と NoOp/InMemory 既定実装 | AI | Confirmed | Ref: ADR-020, ADR-AI-24; `IVKStructuredOutputProcessor` シームを含む; Excludes: Tokenics レート/予算/コスト契約（AI.Synapse 所有） |
| OWN-PORT-ERRORS | AI 共通エラーコード定数と使用量・失敗の共通語彙 | AI | Confirmed | Ref: Synapse C4; RetryAfterMs/FailureDisposition 含む |
| OWN-CATALOG | 静的モデル事実（制限・能力・ライフサイクル） | AI | Confirmed | Ref: Synapse B5 / MEAI §1; 接頭辞推測禁止（不明は Unknown） |
| OWN-TOOL-CONTRACT | ツールのフィルタ・承認・結果切詰めの契約 | AI | Confirmed | 契約のみで実行を持たない。実行点は OWN-TOOL-FILTER; Ref: AgentFramework §3 / MEAI §5 |
| OWN-TOKEN-COUNT | トークン計数の契約と既定の近似実装 | AI | Confirmed | Psyche・Afferent・Efferent 等は本契約を使用。実使用量は OWN-USAGE-ACTUAL |

### Execution

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-MODEL-CALL | 単一の論理モデル呼び出しとクライアント構築 | AI.MEAI | Confirmed | 具体的なベンダー別アダプタは薄サブパッケージ `AI.MEAI.{OpenAI\|Google\|Ollama}` へ分割済み（ARCH-04） |
| OWN-PROVIDER-TRANSLATION | プロバイダ固有のスキーマ・ツール変換 | AI.MEAI | Confirmed | Excludes: AI.Eidos; ベンダー固有ワイヤ変換は `AI.MEAI.{OpenAI\|Google\|Ollama}` へ分割済み |
| OWN-TRANSPORT-RESILIENCE | 単一プロバイダ呼び出し内のリトライと試行ごとのタイムアウト | AI.MEAI | Confirmed | サーキットは OWN-CONN-HEALTH。上位層での再リトライ禁止（Resilience Layering 参照） |
| OWN-FAILOVER-EXECUTION | 候補接続間のフェイルオーバー実行（試行上限・出力コミット後の切替禁止） | AI.MEAI | Confirmed | 意思決定と健康状態は OWN-ROUTE / OWN-CONN-HEALTH（AI.Synapse）に委譲 |
| OWN-USAGE-ACTUAL | プロバイダ応答に基づく実使用量の確定（使用量の唯一の真実源） | AI.MEAI | Confirmed | 推定計数は OWN-TOKEN-COUNT。確定した実使用量は IVKAIInvocationObserver 経由で AI.Synapse に報告。Afferent/Efferent は推定のみ利用 |
| OWN-CALL-IDEMPOTENCY | 論理モデル呼び出し単位の冪等性 | AI.MEAI | Confirmed | ターン保存の冪等性は OWN-TURN-IDEMPOTENCY |
| OWN-TOOL-LOOP | 1 回のモデル呼び出し内における、モデル要求ツールの実行ループ | AI.MEAI | Confirmed | 直接呼び出し時のみ実行。AI.AgentFramework 実行時は単一所有ゲートによりバイパス（OWN-AGENT-RUN が所有） |
| OWN-TOOL-FILTER | ツール呼び出し前後のフィルタリングと監査の実行点 | AI.MEAI | Confirmed | 契約は OWN-TOOL-CONTRACT |
| OWN-OUTPUT-EFFECTS | 最終構造化出力に宣言された効果（ドメインイベント・状態変化）の適用 | AI.Cortex | Confirmed | `IVKOutputEffectHandler` による型付き明示ハンドリング（ドメインプロパティの自動リフレクション禁止） |

### Policy & State

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-ROUTE | 接続選択・フェイルオーバ・アフィニティ固定 | AI.Synapse | Confirmed | 接縫ポート契約は AI（IVKAIRoutingPolicy） |
| OWN-CONN-HEALTH | 接続単位のヘルス（サーキット状態を含む）と失敗時の処置方針 | AI.Synapse | Confirmed | MEAI は失敗を報告するのみ。状態機械プリミティブは Resilience を再利用 |
| OWN-QUOTA | 呼び出し側（テナント・ユーザー）の予算クォータ | AI.Synapse | Confirmed | プロバイダ容量は OWN-PROVIDER-CAPACITY; 内部待機キュー禁止（Reject w/ RetryAfter or Downgrade） |
| OWN-PROVIDER-CAPACITY | プロバイダ側の容量制限（RPM/TPM 等）の追跡と回避 | AI.Synapse | Confirmed | OWN-QUOTA から分離 |
| OWN-CUMULATIVE-QUOTA | 累計クォータ（トークン／コスト）の追跡と上限判定 | AI.Synapse | Confirmed | コスト換算は OWN-COST に依存 |
| OWN-COST | 価格版管理とコスト換算・集計 | AI.Synapse | Confirmed | |
| OWN-CREDENTIAL-REF | 資格情報参照の解決とエンドポイント検証 | AI.Synapse | Confirmed | 解決ポート（IVKAICredentialResolver）は AI で共有し、ポリシーと既定解決を AI.Synapse が所有。秘密の保管は OWN-SECRET-STORE（Host） |
| OWN-SECRET-STORE | 秘密情報の保管とローテーション | Host | Confirmed | Port: AI / AI.Synapse; Ref: Synapse S4 |

### Agents

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-AGENT-RUN | 単一エージェント実行 | AI.AgentFramework | Confirmed | 上限は OWN-AGENT-RUN-BUDGET |
| OWN-AGENT-GROUP | マルチエージェント協調 | AI.AgentFramework | Confirmed | 上限は OWN-AGENT-GROUP-BUDGET |
| OWN-AGENT-WORKFLOW | チェックポイント付き決定論的グラフ実行（プロセス内エージェント用） | AI.AgentFramework | Confirmed | プロセス内（1 リクエスト／セッション周期内）のエージェント有向グラフ実行と軽量チェックポイント再開（HITL 等）。プロセス横断・永続 Outbox／Saga 補償は `VK.Blocks.Workflow` が所有し、AI.Cortex は独自ループを持たない |
| OWN-AGENT-TOOL-POLICY | ツールホワイトリストと人間による承認（HITL） | AI.AgentFramework | Confirmed | |

### Ingress / Egress

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-INGRESS-NORMALIZE | 外部信号（テキスト・音声・知覚・イベント）の正規化 | AI.Cortex | Confirmed | |
| OWN-INPUT-GUARD | ユーザー生入力のガードレール（プロンプト組み立て前） | AI.Cortex | Confirmed | 検出器契約は AI で共有；PII マスク既定は無効（明示的オプトイン） |
| OWN-OUTBOUND-GUARD | 組み立て済み送信リクエスト（RAG・記憶・ツール結果含む）のガードレール | AI.MEAI | Confirmed | 全入力が揃う最後の単一地点であるため MEAI。検出器契約は AI で共有 |
| OWN-EGRESS-GUARD | モデル出力のガードレール（モデレーション・漏洩防止） | AI.Cortex | Confirmed | |
| OWN-EGRESS-STREAM | 出力ストリームの整形・チャンク化・割り込み | AI.Cortex | Confirmed | |
| OWN-EXPRESSION | マルチモーダル表現（音声合成・韻律・ビゼーム） | AI.Cortex | Confirmed | |
| OWN-DELIVERY-WATERMARK | 実配信位置の追跡と報告 | AI.Cortex | Confirmed | EfferentText ペーシング・チャンク配信位置追跡を所有 |
| OWN-COMPLIANCE-MARK | AI 透かしと規制上の開示文 | AI.Cortex | Confirmed | |

### Limits & Budgets

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-INPUT-SIZE | ユーザー入力の最大長制限 | AI.Cortex | Confirmed | 文字数上限（プロトークン計算の事前防御）＋トークン予算超過検知 |
| OWN-PROMPT-BUDGET | 組み立て済みプロンプトのコンテキストウィンドウ収容（裁断） | AI.Psyche | Confirmed | 知識候補側は OWN-KNOWLEDGE-BUDGET。旧: Weaving と Corpus の共同記述を分割 |
| OWN-KNOWLEDGE-BUDGET | 知識候補のトークン予算フィルタ | AI.Corpus | Confirmed | OWN-PROMPT-BUDGET から分離 |
| OWN-REQUEST-CAP | 単一モデルリクエストのハード上限（超過時は型付きエラー） | AI.MEAI | Confirmed | サイレント切詰め禁止 |
| OWN-AGENT-RUN-BUDGET | 単一エージェント実行のステップ数・トークン・時間の上限 | AI.AgentFramework | Confirmed | |
| OWN-AGENT-GROUP-BUDGET | エージェントグループ単位の上限 | AI.AgentFramework | Confirmed | OWN-AGENT-GROUP から分離 |
| OWN-TURN-TIME | 1 ターンの総所要時間予算（デッドライン） | AI.Cortex | Confirmed | Ref: ADR-CTX-02。リトライ・サーキットは持たない |

### Prompt & Conversation

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-PROMPT-ASSEMBLY | プロンプト組み立てとステージ実行 | AI.Psyche | Confirmed | Ref: MEAI §8 |
| OWN-PROMPT-HISTORY | 今回のプロンプトに含める会話履歴の選定 | AI.Psyche | Confirmed | 履歴縮退の 3 行の境界: 本行=1 プロンプト単位 / OWN-RUN-CONTEXT-REDUCTION=1 エージェント実行内 / OWN-MEMORY-COMPRESSION=ターンをまたぐ永続圧縮 |
| OWN-RUN-CONTEXT-REDUCTION | 単一エージェント実行中の肥大化した会話履歴の縮退 | AI.AgentFramework | Confirmed | MEAI の履歴縮退機構を再利用 |
| OWN-HISTORY-MODEL | 会話履歴の型定義と読み書き・コンプライアンス物理削除ポート（Echo） | AI.Psyche | Confirmed | |
| OWN-HISTORY-PERSIST | 会話履歴の永続化実装 | Host | Confirmed | Port: AI.Psyche; 標準テーブルの公式任意 EFCore プリセット実装を AI.Psyche.EFCore として提供（Host は自前実装または AI.Psyche.EFCore 登録を選択可能） |
| OWN-PERSONA-DIRECTIVE | ペルソナ・ディレクティブ・パターンの型定義と読み書きポート | AI.Psyche | Confirmed | 解決・権限確認・既定値決定は OWN-CONTEXT-RESOLUTION（Host） |
| OWN-SESSION-MODEL | 会話スレッドモデル（作成・ターン計数・Continuous 継続・Echo 分岐 Fork）と読み書きポート | AI.Psyche | Confirmed | 終了境界の跨モジュール調停は OWN-SESSION-LIFECYCLE（AI.Cortex） |
| OWN-KEYWORD-KNOWLEDGE | ゼロベクトル DB 依存の軽量キーワード／ルール知識トリガーと読み出しポート | AI.Psyche | Confirmed | ベクトル検索・承認・版管理等の静的権威知識治理は OWN-STATIC-KNOWLEDGE（AI.Corpus） |

### Output Contract

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-OUTPUT-CONTRACT | 出力契約の定義と版管理 | AI.Eidos | Confirmed | Psyche 非依存の独立能力ブロック。永続化レジストリは Host |
| OWN-OUTPUT-NEGOTIATION | 出力表現方式の事前交渉とフォールバック | AI.Eidos | Confirmed | OWN-CATALOG の三値能力を使用（接頭辞推測禁止・プロバイダ固有変換は AI.MEAI 所有） |
| OWN-OUTPUT-PARSE | 出力の抽出・検証・修復・DTO バインド | AI.Eidos | Confirmed | ローカル決定的抽出・構文修復・検証・バインドのみ（暗黙的 LLM 再呼出・サーキット保持禁止） |

### Knowledge & Memory

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-STATIC-KNOWLEDGE | 静的権威知識の取込・承認・版管理・注入 | AI.Corpus | Confirmed | 静的権威知識の収集（メタデータ＋静的コーパス向けベクトル検索）・フィルタ・承認・版管理・注入追跡を所有（AI.Engram の動的記憶想起 OWN-RECALL と分離） |
| OWN-EPISODE | 不変・追記専用のエピソードログ | AI.Engram | Confirmed | 不変性の唯一の例外は OWN-MEMORY-ERASURE |
| OWN-DERIVED-MEMORY | 双時間軸の派生記憶 | AI.Engram | Confirmed | |
| OWN-MEMORY-COMPRESSION | 派生記憶の L1→L2→L3 圧縮と保持 | AI.Engram | Confirmed | |
| OWN-SESSION-SUMMARY | セッション要約の生成 | AI.Engram | Confirmed | |
| OWN-RECALL | 動的記憶の想起と提示 | AI.Engram | Confirmed | 検索実行は OWN-VECTOR-SEARCH に委譲。動的エピソード・派生記憶の想起と認知減衰提示に限定（AI.Corpus の静的権威知識検索と境界確定済み） |
| OWN-MEMORY-ERASURE | 記憶（エピソード・派生記憶）の法令準拠の物理削除（ベクトル索引へのカスケード含む） | AI.Engram | Confirmed | 履歴・監査ログを含む横断削除は OWN-CROSS-STORE-ERASURE |
| OWN-AUDIT-CAPTURE | 非同期・有界 AI 監査キャプチャ、レベル解決、入隊前脱敏、キーセット読取ポート | AI.Vestige | Confirmed | ポート `IVKAIAuditSink` は AI、永続化ポート `IVKAIAuditWriter` / `IVKAIAuditReader` は AI.Vestige が所有 |
| OWN-AUDIT-COMPLIANCE | 監査データの分割 TTL 保持クリーンアップおよびコンプライアンス制御 | AI.Vestige | Confirmed | 分割 TTL クリーンアップは実装済み；GDPR 擦除・整合性ハッシュ鎖は将来拡張 |
| OWN-AUDIT-PERSISTENCE | 監査ログの永続化 | Host | Confirmed | Port: AI.Vestige; 標準 2 テーブルの公式任意 EFCore プリセット実装を AI.Vestige.EFCore として提供（Host は自前実装または AI.Vestige.EFCore 登録を選択可能） |

### Retrieval Infrastructure

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-VECTOR-SCHEMA | ベクトルストアのスキーマ・レジストリ・ライフサイクル | VectorStore | Provisional | manifest 作成時に確定 |
| OWN-VECTOR-INGEST | 埋め込み・量子化・重複排除・書き込み | VectorIngest | Provisional | |
| OWN-VECTOR-SEARCH | 類似検索・フィルタ・ハイブリッド検索 | VectorSearch | Provisional | OWN-RECALL はこれに委譲 |

### Cognition

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-INTENT-CLASSIFY | 単一ターンの意味的意図分診・応答ゲーティング・検索クエリ書換え | AI.Cortex | Confirmed | Ref: ADR-026, Synapse §11; 決定論的ルール検知は AI.Afferent、接続ヘルス・サーキットは AI.Synapse が所有 |
| OWN-ATTENTION-ARBITRATION | 多源コンテキスト候補の意味的顕著性フィルタリングと競合抑制 | AI.Cortex | Confirmed | Ref: ADR-026; 機械的トークン予算裁断（OWN-PROMPT-BUDGET / OWN-KNOWLEDGE-BUDGET）から分離 |
| OWN-PRAGMATIC-APPRAISAL | 単一ターンの語用論的含意・未明言意図（Theory of Mind）評価 | AI.Cortex | Provisional | Ref: ADR-026; 永続的な感情・関係性状態機械は AI.Somatic / Host が所有 |

### Orchestration & Host Boundary

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-TURN-ORCHESTRATION | 単一ターン（1 往復）の認知パイプライン合成と、ライブラリ横断のライフサイクル調整 | AI.Cortex | Confirmed | ドメインロジック・JSON 修復・多ステップエージェントループは持たない（多ステップ自律実行は AI.AgentFramework、永続ワークフローは VK.Blocks.Workflow）; Ref: ADR-CTX-01 / ADR-CTX-02 |
| OWN-SESSION-LIFECYCLE | セッションの有効期限・終了時アクション | AI.Cortex | Confirmed | Ref: ADR-CTX-03 |
| OWN-TURN-IDEMPOTENCY | ターン単位の保存冪等性 | AI.Cortex | Confirmed | 呼び出し単位は OWN-CALL-IDEMPOTENCY |
| OWN-CORRELATION | TraceId・SessionId の相関伝播 | AI.Cortex | Confirmed | Ref: ADR-CTX-04 |
| OWN-CROSS-STORE-ERASURE | 記憶・ベクトル・履歴・監査にまたがる削除の編排 | AI.Cortex | Provisional | 未実装。Host 保有ストアは Host が実行 |
| OWN-TENANT-ISOLATION | テナント分離（実行コンテキスト確立点での強制） | Host | Confirmed | ライブラリは TenantId を検証しない |
| OWN-CONTEXT-RESOLUTION | Persona・Directive・Pattern・Profile の解決・権限確認・既定値・上書き | Host | Confirmed | Port: AI.Psyche（Request が唯一の業務コンテキスト入力） |

## Invariant Prefix Registry

manifest の `## 5. Invariants` で使用する ID 接頭辞。L3 ルール接頭辞（CS/AP/BB/OR/DL/PS）および `OWN` との衝突を禁止します。

| Prefix | Module            |
| :----- | :---------------- |
| AIB    | AI                |
| AFF    | AI.Afferent       |
| AGT    | AI.AgentFramework |
| COG    | AI.Cognitive      |
| CRP    | AI.Corpus         |
| CTX    | AI.Cortex         |
| EFF    | AI.Efferent       |
| EID    | AI.Eidos          |
| ENG    | AI.Engram         |
| MEA    | AI.MEAI           |
| MEG    | AI.MEAI.Google    |
| MEL    | AI.MEAI.Ollama    |
| MEO    | AI.MEAI.OpenAI    |
| PSY    | AI.Psyche         |
| PSE    | AI.Psyche.EFCore  |
| SYN    | AI.Synapse        |
| SYE    | AI.Synapse.EFCore |
| VST    | AI.Vestige        |
| VSE    | AI.Vestige.EFCore |

`VectorStore` / `VectorIngest` / `VectorSearch` の接頭辞は各 manifest 作成時に追加します。

## 対象外・未登録モジュール

- **対象外（保留）**: `AI.Somatic`、`AI.Adapt`、`AI.Praxis`。所有行は登録しない（旧 `OWN-TOOL-DECIDE` は削除）。方針確定後に行を追加する。`PRX` 接頭辞のみ既存 manifest 互換のため残す。
- **統合・廃止予定**: `AI.Cognitive`（ADR-026 により単一ターン認知能力を `AI.Cortex` へ統合し撤去予定。アセンブリ撤去まで `COG` 接頭辞を互換保持）。
- **未登録**: 既存 manifest が参照しているが本表の対象外または未作成のモジュール: `AI.Probe`。所有範囲が確定次第、行を追加してください。
- **AI 外の共有ライブラリ**（所有行なし）: `Resilience`（リトライ・サーキット等の機構。ポリシー所有は Resilience Layering 参照）、`VK.Blocks.Workflow`（ライブラリ横断の長時間トランザクション。`OWN-AGENT-WORKFLOW` との境界は未確定）。

## 未解決事項

1. `AI.MEAI.{OpenAI|Google|Ollama}` 薄サブパッケージの物理分割および `AI.Cortex` 残存 `LoopOrchestration` 撤去の実装適用。
