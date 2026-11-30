# Resilience Ownership Map

Resilience 系 BuildingBlocks（`Resilience`・`Web.Resilience`）における **能力 (Capability) → 唯一の所有モジュール** の対応表です。
各 `module-manifest.md` の `## 1. Ownership` は本表の行 ID を参照し、`vk_be_manifest_lint` が整合性を検証します。

## 規約

- **1 行 = 1 Owner**。共同所有は禁止。
- **ID は不変**。廃止する場合は Capability 先頭に `[Retired]` を付けて行を残す（再採番禁止）。
- **Capability は原則で記述**し、型名・メソッド名を書かない（BASE-12）。
- **コンシューマ側ポリシー所有との関係**:
  - `Resilience` は実行ラッパー機構および報告駆動の健康状態機械のみを所有し、コンシューマ固有の業務ポリシー決定（AI の `OWN-TRANSPORT-RESILIENCE` / `OWN-FAILOVER-EXECUTION` / `OWN-CONN-HEALTH` / `OWN-PROVIDER-CAPACITY` / `OWN-TURN-TIME` 等）は利用側ドメインの Ownership Map（例: [AI Ownership Map](/docs/03-Architecture/AI/ownership-map.md)）が所有する。

## Ownership Rows

| ID | Capability | Owner | Status | Notes |
| :--- | :--- | :--- | :--- | :--- |
| OWN-RES-PIPELINE | 合成レジリエンスパイプラインの構築・名前付きレジストリ・統一実行ポートおよびテレメトリ計装 | Resilience | Confirmed | Polly v8 エンジン統合を含む |
| OWN-RES-RETRY | 実行ラップ型リトライ戦略（定数・線形・指数・相関除去ジッタ、動的 Retry-After 遅延、非冪等保護、スライディング窓リトライ予算） | Resilience | Confirmed | 業務上の再試行可否ポリシー定義は呼出側が指定 |
| OWN-RES-TIMEOUT | 単一試行および全体操作のタイムアウト強制（協調的キャンセル・悲観的中断、TimeProvider 決定論制御） | Resilience | Confirmed | |
| OWN-RES-ADMISSION | パーティションキー別の単一ノード並行度隔離（キュー付きバルクヘッド）およびクライアント側レート制限（スライディング窓・トークンバケット） | Resilience | Confirmed | Web 側サーバリクエスト制限は OWN-RES-WEB-RATELIMIT |
| OWN-RES-HEALTH | 報告駆動型の接続／キー単位サーキットおよびヘルス状態機械（4状態、連続失敗・失敗率・遅延率判定、単調延長クールダウン、半開試行リース、手動隔離） | Resilience | Confirmed | AI 接続単位の方針適用は AI.Synapse (OWN-CONN-HEALTH) に委譲 |
| OWN-RES-STREAMING | ストリーミング実行における初回チャンク確定前限定のリカバリウィンドウ制御 | Resilience | Confirmed | 初回チャンク出力後は終端扱い |
| OWN-RES-FALLBACK-CHAOS | 実行時フォールバック合成および決定論的フォールトインジェクション（遅延・失敗注入） | Resilience | Confirmed | |
| OWN-RES-HTTP | アウトバウンド HTTP クライアント向けレジリエンスハンドラ連携と Retry-After メタデータ伝播 | Resilience | Confirmed | |
| OWN-RES-WEB-RATELIMIT | インバウンド ASP.NET Core エンドポイント向け結果認識型レート制限ミドルウェアおよび 429 ProblemDetails 整形 | Web.Resilience | Confirmed | |

## Invariant Prefix Registry

manifest の `## 5. Invariants` で使用する ID 接頭辞。L3 ルール接頭辞（CS/AP/BB/OR/DL/PS）および `OWN` との衝突を禁止します。

| Prefix | Module         |
| :----- | :------------- |
| RES    | Resilience     |
| WRS    | Web.Resilience |
