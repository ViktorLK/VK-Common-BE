# 🧠 AI Cognitive Architecture (`docs/03-Architecture/AI`)

本文書は、`VK.Blocks` における AI 認知基盤（Ports 定義、MEAI アダプター、MAF 自律エージェント編成）のシステムアーキテクチャ仕様書です。
`Microsoft.SemanticKernel` の完全退役（ADR-019）に伴い、ゼロ外部依存の Core Ports（ADR-020）、決定論的洋葱型ミドルウェア（ADR-021）、およびコンパイル時零反射ツール生成（ADR-022）に基づいて構築されています。

---

## 🏛️ パッケージ分層と責務境界 (`ARCH-01`, `ARCH-02`)

```mermaid
flowchart TD
    App["Host Application / BFF / Labs"] --> Agents["VK.Blocks.AI.Agents\n(Microsoft Agent Framework / MAF)"]
    App --> Ext["VK.Blocks.AI.Extensions\n(Microsoft.Extensions.AI / MEAI)"]
    Agents --> Ext
    Agents --> Core["VK.Blocks.AI\n(Pure Zero-SDK Ports)"]
    Ext --> Core
    Ext --> VS["VK.Blocks.VectorStore\n(Embeddings Integration)"]
    Core --> VKCore["VK.Blocks.Core\n(Result&lt;T&gt;, VKGuard)"]

    style Core fill:#1e293b,stroke:#3b82f6,stroke-width:2px,color:#fff
    style Ext fill:#0f172a,stroke:#10b981,stroke-width:2px,color:#fff
    style Agents fill:#334155,stroke:#f59e0b,stroke-width:2px,color:#fff
```

| パッケージ | Layer | 外部依存 | 主な責務 |
| :--- | :--- | :--- | :--- |
| **`VK.Blocks.AI`** | Tier 2 (Domain Port) | **なし**（`VK.Blocks.Core` のみ） | `IVKChatEngine`, `IVKTextEngine`, `IVKSpeechEngine`, `IVKTranscriptionEngine`, `IVKImageGenerationEngine`, `IVKAgent`, `IVKAtomicTool` などの純粋 Port 契約、定数エラーコード（`VKAIErrors`）、Options 定義 |
| **`VK.Blocks.AI.Extensions`** | Tier 3 (Adapter) | `Microsoft.Extensions.AI`<br/>OpenAI, Azure, Ollama, Google SDKs<br/>`Microsoft.Extensions.Http.Resilience` | MEAI（`IChatClient`, `IEmbeddingGenerator`）を純粋 Port に適合。決定論的 7 層パイプライン（Injection, Privacy, OTel, Audit, Idempotency, Function, TokenGovernance）の構成 |
| **`VK.Blocks.AI.Agents`** | Tier 2 (Cognitive Engine) | `Microsoft.Agents.AI`<br/>`Microsoft.Agents.AI.Workflows` | `ChatClientAgent` による `IVKAgent` 実装、MAF ワークフロー（Sequential, Concurrent）による自律型マルチエージェント協調（`IVKAgentGroup`）、状態永続化（`IVKAgentThreadStore`） |

---

## ⚡ 決定論的ミドルウェアパイプライン (ADR-021)

`ChatClientBuilder` によるチャットクライアント構成順序は、セキュリティと決定論性（`ARCH-05`, `ARCH-12`）のため静的に固定されています：

```
[Inbound Request]
  │
  ▼
1. Prompt Injection Guard (PromptInjectionChatClient)
   - 攻撃プロンプトを最外周で遮断。
  │
  ▼
2. Privacy PII Masking (PrivacyChatClient)
   - 機密情報をマスキング。非テキスト AIContent (Data/Uri/ToolCalls) は完全保持。
  │
  ▼
3. OpenTelemetry (UseOpenTelemetry)
   - サニタイズ済みメッセージのメトリクス・分散トレースを計測 (OR.01)。
  │
  ▼
4. Audit Logging (AuditChatClient)
   - 実行所要時間とトークン数の構造化ログ記録 (OR.01, FS-11)。
  │
  ▼
5. Idempotency & Caching (IdempotencyChatClient)
   - キャッシュヒット時はツール呼び出しおよびレート制限トークン消費を完全にバイパス (FS-06)。
  │
  ▼
6. Function Invocation (UseFunctionInvocation)
   - ツール実行ループ。各ラウンドで最内周ガバナンスを再帰適用。
  │
  ▼
7. Token Governance & Pruning (TokenGovernanceChatClient)
   - レート制限 (IVKTokenRateLimiter) 検証、スライディングウィンドウ履歴縮退 (IVKAIContextPruner)、トークン集計。
  │
  ▼
[Target LLM Provider (OpenAI / Azure / Ollama / Google Gemini via Resilient HttpClient)]
```

---

## 🔧 零反射ツール生成 (ADR-022)

Roslyn Incremental Source Generator（`VKAIToolGenerator`）により、`[VKAITool]` および `[VKAIToolParameter]` 属性が付与されたクラス・メソッドからコンパイル時に静的な `IVKAtomicTool` 実装クラスが生成されます。
実行時リフレクション（`Scrutor`, `MethodInfo.Invoke`）を完全に排除し、Native AOT に適合します（`AP.01`）。

---

## 関連仕様・ADR

- [RFC-001: MEAI & MAF Migration](/docs/02-RFCs/AI/rfc-001-migration-to-meai-and-agent-framework.md)
- [ADR-019: Migration from Semantic Kernel to MEAI and MAF](/docs/04-ArchitectureDecisionRecords/AI/adr-019-migration-from-semantic-kernel-to-meai-and-maf.md)
- [ADR-020: Pure Isolation of VK.Blocks.AI Core Ports](/docs/04-ArchitectureDecisionRecords/AI/adr-020-pure-isolation-of-vk-blocks-ai-core-ports.md)
- [ADR-021: Deterministic MEAI Middleware Pipeline](/docs/04-ArchitectureDecisionRecords/AI/adr-021-deterministic-meai-middleware-pipeline.md)
- [ADR-022: Compile-Time AIFunction Generation and Multi-Agent Workflows](/docs/04-ArchitectureDecisionRecords/AI/adr-022-compile-time-aifunction-and-agent-workflows.md)

