# ADR-AI-24: Ultra-Thin Structured Output Seam in VK.Blocks.AI and Single-Pass AI.Cortex Bridge

- **Status**: Accepted
- **Date**: 2026-11-29
- **Area**: AI / Output Contract Seam, Psyche Purity & Turn Orchestration
- **Related ADRs**: [ADR-020 (Pure Isolation of Ports)](/docs/04-ArchitectureDecisionRecords/AI/adr-020-pure-isolation-of-vk-blocks-ai-core-ports.md), [ADR-023 (Agent Framework Boundaries)](/docs/04-ArchitectureDecisionRecords/AI/adr-023-agent-framework-boundaries-and-guardrails.md)

---

## Context

`VK.Blocks.AI.Eidos` を `VK.Blocks.AI.Psyche` から完全に分離したことで、`AI.Eidos` は純粋なゼロ I/O・ゼロ会話状態能力ブロックとなった。一方で、`AI.Psyche` パイプライン（および下流の `AI.Efferent.OutputEffects`・`AI.Cortex.ProcessTurnAsync<TDto>`）と非会話コンシューマ（`AI.Engram`・`AI.Cognitive`）の双方を、`ARCH-01`（単方向依存）と `CTX-02`（ターン単位リトライ禁止）を破らずに再接続する必要が生じた。

また、`AI.Eidos` からOpenAI向けのスキーマ変換を削除したことに伴い、`AI.MEAI.OpenAI` 側でのプロバイダ固有変換（`OWN-PROVIDER-TRANSLATION`）を復元する必要もあった。

---

## Options Considered

1. **Option 1: `AI.Eidos` に `AI.Psyche` ステージ／ミドルウェアを戻す（`AI.Eidos -> AI.Psyche` 復活）**
   - Pros: 既存のパイプライン登録をそのまま使える。
   - Cons: `AI.Engram` や `AI.Cognitive` といった非会話コンシューマが不要な `AI.Psyche` を推移参照することになり、デカップリングの目的を損なう。

2. **Option 2: 専用の橋渡しパッケージ `VK.Blocks.AI.Psyche.Eidos` を新設する**
   - Pros: `AI.Psyche` と `AI.Eidos` を完全に無傷のまま維持できる。
   - Cons: サードパーティ SDK 境界も独立デプロイ境界もない1対の Stage + Middleware のためだけにアセンブリを分割することになり、`ARCH-04`（Packaging Integrity）に反する過剰分割となる。

3. **Option 3: `VK.Blocks.AI` に極薄の2フェーズシームを定義し、`AI.Eidos` が実装、`AI.Cortex` が単一パス橋渡しを担う（採用）**
   - Pros:
     - `VK.Blocks.AI` の `IVKStructuredOutputProcessor`（`PrepareAsync` + `Complete`）に Eidos 固有語彙（Negotiation / ToleranceMode 等）を漏らさず、利用意図と結果エンベロープのみを表現できる。
     - `AI.Psyche` は最小純粋ランタイムのまま変更ゼロを維持できる。
     - `AI.Cortex` は `AI.Eidos` を一切参照せず（`forbidden: VK.Blocks.AI.Eidos` 維持）、`AI.Engram`・`AI.Cognitive` も `AI.Eidos` への直接プロジェクト参照を外せる。
   - Cons:
     - `AI.Cortex` を経由せず `AI.Psyche` 単体を直接呼び出すホストでは、自動構造化パイプライン橋渡しは有効にならない（ホスト側で必要時に `IVKStructuredOutputProcessor` または `AI.Cortex` を利用する）。

---

## Decision & Rationale

**Option 3 を採用する。**

1. **Ultra-Thin 2-Phase Seam in `VK.Blocks.AI` (`BASE-01`, `ARCH-02`, `ARCH-05`)**:
   - `IVKStructuredOutputProcessor`（`IsConfigured`, `PrepareAsync`, `Complete`）、`VKStructuredOutputRequest`、`VKStructuredOutputPreparation`、`VKStructuredOutputResult`、`VKStructuredOutputProcessorExtensions`、`IVKNaturalLanguageContent` を `VK.Blocks.AI` に追加する。
   - 既定の `Fallback` 実装として `NoOpStructuredOutputProcessor` を `TryAddSingleton` 登録し、構造化出力が明示要求されたにもかかわらず `AI.Eidos` が未登録の場合は、サイレントに無視せず `VKAIErrors.StructuredOutputNotConfigured` で Fail-Closed する（`BASE-04`）。
   - `VKAIEidosBlock` は `EidosStructuredOutputProcessor` を `Provided` 層として登録し、`NoOpStructuredOutputProcessor` のみを決定論的に置換する（ホスト側のカスタム登録は登録順に依存せず保持）。

2. **Single-Pass Psyche Bridge in `AI.Cortex` (`CTX-01`, `CTX-02`)**:
   - `StructuredOutputPrepareStage`（Before 400）が `VKStructuredOutputRequest` を検知して `IVKStructuredOutputProcessor.PrepareAsync` を呼び出し、`VKChatArgs` および `PromptJson` 用セグメントを `VKPsycheContext` へ注入する。
   - `StructuredOutputMaterializeMiddleware`（Middleware 500）が `await next()` 直後に **1回のみ** `IVKStructuredOutputProcessor.Complete` を呼び出し、`VKAIConstants.StructuredModelMetadataKey` への設定と `IVKNaturalLanguageContent` の投影を行う。
   - ターン内の暗黙的な LLM 再呼出ループは `CTX-02` に従い禁止とし、検証失敗時は `AdvisoryCorrectivePrompt` メタデータ付きの型付き `VKResult.Failure` を返却する。

3. **3-Tier On/Off Control (`AIB-07`, `BASE-04`)**:
   - **Assembly tier**: `AddVKAIEidosBlock()` の登録有無で `IVKStructuredOutputProcessor.IsConfigured` が決まる。未登録時は純粋テキスト要求のみ通し、構造化要求は Fail-Closed する。
   - **Configuration tier**: `VKTurnOrchestrationOptions.EnableStructuredOutput`（既定 `true`）でパイプライン全体の有効/無効を制御し、`false` 時に構造化要求が来た場合は `VKAIErrors.StructuredOutputDisabled` を返す（リクエスト引数による総スイッチ迂回を禁止）。
   - **Per-call tier**: `VKStructuredOutputRequest` の付与有無（または `ProcessTurnAsync<TDto>` 呼出）でターン単位の Opt-in を行う。

4. **Vendor Schema Translation in `AI.MEAI.OpenAI` (`OWN-PROVIDER-TRANSLATION`)**:
   - `IVKMEAIProviderAdapter.TranslateResponseSchema` を追加し、`OpenAIProviderAdapter` / `AzureOpenAIProviderAdapter` が `OpenAISchemaSanitizer` を通じて Strict Mode 変換を担う。

---

## Consequences & Trade-offs

- **プラスの影響**:
  - `AI.Psyche`・`AI.Eidos`・`AI.Cortex`・`AI.Engram`・`AI.Cognitive` の依存グラフが完全に単方向・疎結合となり、`AI.Efferent.OutputEffects` と `AI.Cortex.ProcessTurnAsync<TDto>` の断絶が解消される。
  - すべての OpenAI Strict Schema 変換が `OWN-PROVIDER-TRANSLATION` の所有者である `AI.MEAI.OpenAI` に集約される。
- **トレードオフ**:
  - `AI.Cortex` を使わずに `IVKPsychePipeline` を直接駆動する特殊なホストは、構造化出力を自動実行したい場合に独自ステージを登録するか `AI.Cortex` を経由する必要がある。
