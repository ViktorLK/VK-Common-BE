# VK.Blocks.Resilience

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

## はじめに

**VK.Blocks.Resilience** は、分散システム、外部 HTTP 通信、および AI / LLM ワークロードの基盤として、ドメイン非依存のレジリエンス実行プリミティブとレポート駆動型ヘルスステートマシンを提供するビルディングブロックです。

Polly v8（`Polly` / `Microsoft.Extensions.Resilience` / `System.Threading.RateLimiting`）および `VK.Blocks.Core` と統合された単一パッケージ構成により、事前コンパイル済みのパイプライン実行、パーティション分割されたリソース保護、事前設定済みプロファイル（`Default`, `Http`, `Database`, `Cache`）、および上流ガバナンス層からのアウトカム・クールダウン報告によるサーキットブレーカー状態遷移を一貫した `VKResult<T>` / 型付き拒否例外モデルで提供します。

各戦略は独立した垂直スライス（Vertical Slice）として設計されており、Source Generator による自動化された DI 登録、OpenTelemetry 準拠の可観測性（`Meter` / `ActivitySource` / `[LoggerMessage]`）、および `TimeProvider` 注入による決定論的な時間制御を備えています。

---

## アーキテクチャ

### 設計原則・パターン

| カテゴリ | 適用パターン |
|:---------|:-------------|
| **設計原則** | SOLID, Contract-First, Explicit Failure Model (`VKResult<T>`), Zero Implicit Globals (`TimeProvider`) |
| **設計パターン** | Strategy, Pre-Compiled Pipeline, Builder, Registry, Report-Driven State Machine, Feature Toggle |
| **アーキテクチャスタイル** | Clean Architecture, Vertical Slice Architecture, Port and Adapter (`IVKResilienceExecutor`) |
| **レジリエンス戦略** | Total / Attempt Timeout (Optimistic & Pessimistic), Backoff Retry + Decorrelated Jitter + Retry Budget, 4-State Partitioned Circuit Breaker, Sliding Window & Token Bucket Rate Limiting, Queued Bulkhead, Fallback, Chaos Injection, Pre-First-Chunk Streaming Recovery, SWR Caching |

### モジュール構造と責務境界

```mermaid
graph TB
    subgraph "VK.Blocks.Resilience"
        direction TB
        Block["VKResilienceBlock<br/>[VKBlockMarker]"]

        subgraph "Pipeline & Execution Engine (Common)"
            Executor["DefaultResilienceExecutor<br/>(IVKPolicyRegistry + Polly Provider)"]
            Pipeline["DefaultResiliencePipeline<br/>(Pre-Compiled Chain & Streaming)"]
            Builder["DefaultPolicyBuilder<br/>(IVKPolicyBuilder)"]
            Registry["DefaultPolicyRegistry<br/>(Default / Http / Database / Cache)"]
            Exceptions["Typed Rejection Exceptions<br/>(VKResilienceRejectedException)"]
        end

        subgraph "Strategy Slices & Health State Machines"
            direction LR
            CB["CircuitBreaker<br/>(4-State + Report-Driven)"]
            RT["Retry<br/>(4 Backoff Modes + RetryBudget)"]
            TO["Timeout<br/>(Total + Attempt)"]
            FB["Fallback<br/>(Typed VKResult / Exception)"]
            RL["RateLimiting<br/>(Atomic TryAcquire + TokenBucket)"]
            BH["Bulkhead<br/>(SemaphoreSlim + Queue)"]
            Cache["Caching SWR<br/>(Stale While Revalidate)"]
        end

        subgraph "Observability & Transport"
            direction TB
            Diag["ResilienceDiagnostics<br/>(Histogram / Counters / LoggerMessage)"]
            Http["VKResilienceDelegatingHandler<br/>(408 / 429 / 5xx + Retry-After)"]
            Health["VKResilienceHealthCheck"]
        end
    end

    Core["VK.Blocks.Core"]
    Polly["Polly / Microsoft.Extensions.Resilience"]

    Block --> Executor
    Block --> Registry
    Block --> CB
    Block --> RT
    Block --> TO
    Block --> FB
    Block --> RL
    Block --> BH
    Block --> Cache
    Block --> Diag
    Block --> Health
    Block -.->|depends on| Core
    Executor -.->|integrates| Polly
```

### 所有権と委譲境界

- **所有範囲**: 共通レジリエンス実行ラッパー、およびキー単位のレポート駆動型ヘルスステートマシン。
- **委譲範囲**: トランスポート障害復旧ポリシーおよびフェイルオーバー候補選択は `AI.MEAI`、接続ヘルス・キャパシティ統治は `AI.Synapse`、ターン時間バジェット制御は `AI.Cortex`、分散状態ストアはキャッシュ／永続化モジュールが所有します。

---

## 主な機能一覧

### 1. 複合パイプライン・統一エグゼキューター（Pipeline, Registry & Executor）
- **`IVKResilienceExecutor` / `DefaultResilienceExecutor`**:
  - `IVKPolicyRegistry`（VK パイプライン）および `ResiliencePipelineProvider<string>`（Polly パイプライン）の両方を名前解決し、未登録プロファイルは `VKResiliencePipelines.Default` へフォールバックします（`NoOpResilienceExecutor` は明示的フォールバッククラスとして維持）。
  - 例外返却メソッド（`ExecuteAsync`）では拒否を型付き例外（`VKCircuitBrokenException`, `VKTimeoutRejectedException`, `VKRateLimitRejectedException`, `VKBulkheadRejectedException`, `VKResilienceRejectedException`）へ変換し、`ExecuteResultAsync` では `VKResult.Failure<T>` として返却します。呼び出し元キャンセル（`OperationCanceledException`）はそのまま再スローします。
- **`DefaultResiliencePipeline`**:
  - コンストラクタでポリシーデリゲートチェーンを事前コンパイルし、実行ごとの `Stopwatch.GetTimestamp()` による実行時間計測を行います。
  - **`ExecuteStreamingAsync<T>`**: 最初のチャンク取得のみレジリエンスパイプラインで保護し、初回のチャンク確定時（`context.FirstChunkCommitted = true`）以降はリトライやフェイルオーバーを行わず後続チャンクを直接ストリームします。
- **`IVKPolicyBuilder`**:
  - `AddTotalTimeout`, `AddAttemptTimeout`, `AddRetry`（バックオフ種別・上限遅延・カスタム遅延・リトライバジェット指定）, `AddPartitionedCircuitBreaker`, `AddPartitionedBulkhead`, `AddPartitionedRateLimiter`, `AddFallback`, `AddChaos` を提供します。

### 2. レポート駆動型 4 状態サーキットブレーカー（Circuit Breaker）
- **4 状態管理（`VKCircuitState`）**: `Closed`, `Open`, `HalfOpen`, `Isolated`（手動隔離）。
- **O(1) メトリクス評価**: 連続失敗数（`ConsecutiveFailureThreshold`）、失敗率（`FailureThreshold`）、スローコール率（`SlowCallDurationThreshold` / `SlowCallRateThreshold`）によるトリップ判定。
- **レポート駆動 API（`IVKCircuitBreaker`）**: `RecordOutcome`, `RecordCooldown`（オープン中の単調増加クールダウン延長）, `Isolate`, `Reset`, `ReleaseHalfOpenProbe`, `GetSnapshot`（`VKCircuitHealthSnapshot`）, `GetCooldownUntil`, `StateChanged` イベント。
- 読み取り専用の `GetState` / `GetSnapshot` はプローブ数を変更せず、キャンセルや例外中断時は `ReleaseHalfOpenProbe` でプローブ枠を安全に返却します。

### 3. 高度なリトライとリトライバジェット（Retry & Retry Budget）
- **4 種のバックオフ戦略（`VKRetryBackoffType`）**: `Constant`, `Linear`, `Exponential`, `DecorrelatedJitter`。
- **動的待機制御**: `VKResilienceContext.RetryAfter` やカスタム `delayGenerator`、および `MaxDelay` 上限による遅延算出。
- **べき等性保護**: `context.IsIdempotent == false` の場合は自動リトライを抑制します。
- **リトライバジェット（`IVKRetryBudget` / `DefaultRetryBudget`）**: 秒間ベースのリクエスト比率（`RetryBudgetRatio`）および最小許可数（`MinRetriesPerSecond`）でリトライ嵐を防止し、枯渇時は `VKResilienceErrors.RetryBudgetExhausted` を返却します。

### 4. タイムアウト・バルクヘッド・レート制限・フォールバック・カオス
- **Timeout（`LocalTimeoutExecutor`）**: `TotalTimeout` / `AttemptTimeout` の分離と `TimeProvider` 連動の `CancellationTokenSource` による協調的（Optimistic）および非協調的（Pessimistic）タイムアウト。
- **Bulkhead（`LocalBulkhead`）**: ロック内での `SemaphoreSlim.Wait(0)` 同期と `TimeProvider` ベースのキュータイムアウト制御。
- **Rate Limiting（`LocalRateLimiter` / `LocalTokenBucketLimiter`）**: `Queue<DateTimeOffset>` を用いた O(1) 償却のスライディングウィンドウ原子的 `TryAcquire` およびトークンバケット制御。
- **Fallback（`FallbackResiliencePolicy`）**: `VKResult` / `VKResult<T>` と条件述語（`shouldHandle`）・コールバック（`onFallback`）を備えたフォールバックポリシー。
- **Chaos（`ChaosResiliencePolicy`）**: `InjectionRate`, `InjectedLatency`, `ExceptionGenerator`, `ErrorGenerator`（`TimeProvider` 使用）による障害・遅延注入。

### 5. HTTP 統合（HttpClient Integration）
- **`AddVKStandardResilienceHandler`**: DI のハンドラ生成ファクトリ内で `IVKPolicyRegistry.GetOrAddPipeline` によりパイプラインを遅延初期化します。
- **`VKResilienceDelegatingHandler`**: `408 Request Timeout`, `429 Too Many Requests`, `5xx` 応答を障害として扱い、`Retry-After` ヘッダー（`Delta` / `Date`）を解析して `context.RetryAfter` へ設定します。

### 6. 可観測性とヘルスチェック（Observability & Health Checks）
- **`ResilienceDiagnostics`**: `[VKBlockDiagnostics<VKResilienceBlock>]` と `[LoggerMessage]` による構造化ログ、および以下の OpenTelemetry メトリクスを提供します。
  - `vk.resilience.pipeline.execution.duration`（`Histogram<double>`）
  - `vk.resilience.strategy.execution.count`（`Counter<long>`）
  - `vk.resilience.retry.attempt.count`（`Counter<long>`）
  - `vk.resilience.rejection.count`（`Counter<long>`）
  - `vk.resilience.circuit_breaker.open.count`（`UpDownCounter<long>`）
- **`VKResilienceHealthCheck`**: クールダウン中のサーキットブレーカーを監視し、`Degraded` 状態と診断データを報告します。

---

## クイックスタート

### 1. DI 登録

```csharp
// Program.cs / Startup.cs
services.AddVKResilienceBlock(configuration)
    .AddVKResilienceDefaultFeatures();
```

登録時に標準プロファイル（`VKResiliencePipelines.Default`, `Http`, `Database`, `Cache`）が `IVKPolicyRegistry` に遅延シードされ、`IVKResilienceExecutor` として `DefaultResilienceExecutor` が構成されます。

### 2. パイプラインの構築と実行

```csharp
var pipeline = registry.GetOrAddPipeline("ExternalServiceCall", builder =>
{
    return builder
        .AddTotalTimeout(TimeSpan.FromSeconds(15))
        .AddRetry(
            backoffType: VKRetryBackoffType.DecorrelatedJitter,
            maxRetries: 3,
            initialDelay: TimeSpan.FromMilliseconds(200),
            maxDelay: TimeSpan.FromSeconds(5))
        .AddPartitionedCircuitBreaker(
            circuitBreakerKey: "external-api",
            keySelector: ctx => ctx.ConnectionId ?? "default",
            durationOfBreak: TimeSpan.FromSeconds(30))
        .AddAttemptTimeout(TimeSpan.FromSeconds(5))
        .Build();
});

var context = VKResilienceContext.Create("CallOrderApi", traceId: "trace-123")
    .WithConnectionId("primary-node")
    .WithIdempotent(true);

var result = await pipeline.ExecuteAsync(async (ctx, ct) =>
{
    return await externalClient.CallApiAsync(ct);
}, context);
```

### 3. ストリーミング実行（初回チャンク確定前のみ保護）

```csharp
await foreach (var chunk in pipeline.ExecuteStreamingAsync(
    (ctx, ct) => streamClient.StreamTokensAsync(ct),
    context,
    cancellationToken))
{
    // 最初のチャンク到着で ctx.FirstChunkCommitted == true となり、以降は直接ストリームされます
}
```

### 4. HttpClient での標準利用

```csharp
services.AddHttpClient("OrderServiceClient")
    .AddVKStandardResilienceHandler();
```

---

## ライセンス

MIT License — 詳細は [LICENSE](/LICENSE) を参照してください。
