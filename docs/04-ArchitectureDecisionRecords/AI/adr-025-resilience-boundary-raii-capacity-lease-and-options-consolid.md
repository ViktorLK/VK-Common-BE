# ADR-AI-25: Resilience Boundary, RAII Capacity Lease & Options Consolidation

- **Status**: Accepted
- **Date**: 2026-12-05
- **Area**: AI / Resilience, Routing, Leasing & Options Governance
- **Related ADRs**: [ADR-020 (Pure Isolation of Ports)](/docs/04-ArchitectureDecisionRecords/AI/adr-020-pure-isolation-of-vk-blocks-ai-core-ports.md), [ADR-021 (Deterministic MEAI Middleware Pipeline)](/docs/04-ArchitectureDecisionRecords/AI/adr-021-deterministic-meai-middleware-pipeline.md)

---

## Context

`VK.Blocks.Resilience`、`VK.Blocks.AI`、`VK.Blocks.AI.MEAI`、`VK.Blocks.AI.Synapse` の間で以下の構造的乖離と障害要因が顕在化した。

1. **HalfOpen プローブデッドロックと TPM 予約リーク**: `AIFailoverChatClient` で候補選択（`SelectCandidateAsync` / `SelectNextCandidateAsync`）が成功した直後、`BindSelectionAsync`（資格情報解決やアダプタ構築）が失敗すると、MEAI `FailoverChatClient` 仕様により `OnRoutingUpdateAsync` が呼ばれない。結果として `VKAIRouteSelection.Dispose()` だけでは `HalfOpenTrialInFlight` と予約済み TPM 予算が返却されず、ノードの永久デッドロックやクォータ枯渇を引き起こす。
2. **健常ノードの誤遮断**: `DefaultAIInvocationObserver` が `outcome.Duration`（ストリーミング総時間）を `SlowCallDurationThreshold` に渡し、かつ失敗閾値（既定 3）をそのまま `minimumThroughput` に流用しているため、通常の長文ストリーミングが 3 回成功するだけでサーキットブレーカーが誤作動する。
3. **リトライ・タイムアウトの多重化と空オプション**: `BackoffMultiplier` が `UseJitter: true` 時に無視される、`AIMEAITransportResilienceHandler` が `500`/`501`/`505` を再送し長時間の `503 Retry-After` でフェイルオーバーを阻害する、`VKAIMEAIProviderSettings.TimeoutSeconds` や `VKChatOptions.StreamingEnabled`・`IVKAIGovernanceOptions`・`VKQuotaOptions` の重複設定が実行時に効かない。
4. **並行キャッシュ競合と単一フライト欠如**: `candidateClients` の FIFO 駆逐競合による `KeyNotFoundException`、`IdempotencyChatClient` の同時同一 `TurnId` 貫通および空文字キー衝突、`KeyedService.AnyKey` による DI オーバーライド貫通。

---

## Options Considered

1. **Option 1: 既存の互換性を維持したまま局所パッチのみを適用する**
   - Pros: 破壊的変更を避けられる。
   - Cons: 無効なオプション（`TimeoutSeconds`, `StreamingEnabled`, `IVKAIGovernanceOptions` 等）と二重のサーキット設定が公開 API に残り続け、運用上の誤設定と障害が再発する。

2. **Option 2: 破壊的変更を許容し、4ライブラリの責務境界と単一真源オプションへ全面統合する（採用）**
   - Pros: 責務の重複・真空・死設定を一掃でき、RAII リースによる決定的リソース回収と工業水準の耐障害性を確立できる。
   - Cons: 既存の無効オプションを参照している下流コードおよびテストの更新が必要となる。

---

## Decision & Rationale

**Option 2 を採用する。**

1. **`VK.Blocks.Resilience`（ドメイン非依存のレジリエンス原語）**:
   - `RetryResiliencePolicy`: `UseJitter: true` 時もカスタム `backoffMultiplier` を尊重し（等価ジッター適用）、`maxDelay` により `Retry-After` スリープを上限クランプする。
   - `IVKCircuitBreaker` / `DefaultCircuitBreaker`: `RecordOutcome` に `slowCallMinimumThroughput` と `slowCallDurationThreshold` を分離導入し、失敗閾値変更がスローコール判定サンプル数を引き下げないようにする。

2. **`VK.Blocks.AI`（純粋契約・シーム）**:
   - 死設定となっていたモダリティ別 `IVKAIGovernanceOptions` 実装・`IVKAIProviderOptions` の `ApiKey`/`Endpoint`・`VKChatOptions.StreamingEnabled` を廃止する。
   - `VKChatArgs` に `ScopeKey` と `CorrelationTags` を追加し、マルチテナント分離と観測相関を型安全に伝播する。
   - `VKAIRouteSelection.Dispose()` を `Interlocked` により厳密に冪等化する。

3. **`VK.Blocks.AI.Synapse`（クロスコールガバナンス）**:
   - サーキット設定（`ProviderCooldown`, `CircuitBreakerFailureThreshold`, `SlowTtftThreshold`, `SlowCallMinimumThroughput`）を `VKAIResilienceOptions` に一元化し、`VKQuotaOptions` の重複フィールドを削除する。
   - `InFlightAttemptRegistry` と合成 `SynapseAttemptLease` を導入し、未観測のまま `Dispose()` されたリースから `HalfOpen` プローブと事前予約 TPM を同期・決定的に補償解放する。
   - スローコール判定を `TimeToFirstToken ?? Duration` に是正し、`VKRoutingOptions.MaxFallbackAttempts`・`VKAIProfile.Strategy` の実適用、および `DefaultAIFailurePolicy` のタイムアウト停止一貫性を確保する。

4. **`VK.Blocks.AI.MEAI`（ステートレス実行プレーン）**:
   - `VKAIMEAIProviderSettings.TimeoutSeconds` を廃止し、`VKAIMEAITransportResilienceOptions`（`AttemptTimeout`, `MaxRetryDelay`, `ProviderAttemptTimeouts`）を単一タイムアウト真源とする。
   - `AIMEAITransportResilienceHandler` のリトライ対象を `502`/`503`/接続前ネットワークエラーのみに限定し、`MaxRetryDelay` を超える `Retry-After` は即時上位フェイルオーバーへ委譲する。非シーク可能ストリームの破壊を防止する。
   - `AttemptScopedChatClient` のツール副作用判定を「最後の User メッセージ以降」に限定し、副作用検知時は `WithIdempotent(false)` でトランスポート再送も遮断する。
   - 共通 `BoundedLruCache` と参照カウント付き `RefCountedClient` による安全なキャッシュ解放、`IdempotencyChatClient` の Single-Flight 化と空キー排除、および `MEAIClientRegistry<TClient>` による決定的 Keyed DI 登録を導入する。

---

## Consequences & Trade-offs

- **プラスの影響**:
  - `HalfOpen` デッドロック・TPM 予約リーク・健常ノード誤遮断・キャッシュ競合 `KeyNotFoundException` が構造的に根絶される。
  - 設定と実行時挙動が 1 対 1 で一致し、マルチテナント隔離が `IVKChatEngine` 経由でも保証される。
- **トレードオフ**:
  - `TimeoutSeconds` / `StreamingEnabled` / `IVKAIGovernanceOptions` 等を参照していた呼び出し元およびテストコードは移行修正が必要となる。
