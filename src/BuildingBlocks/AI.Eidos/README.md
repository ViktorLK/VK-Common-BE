# VK.Blocks.AI.Eidos

[![.NET 10](https://img.shields.io/badge/.NET-10.0-blue.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

## はじめに (Introduction)

`VK.Blocks.AI.Eidos` は、LLM（大規模言語モデル）の応答出力を **構造化された型安全なドメインオブジェクト** へ変換するための、**ゼロ I/O・ゼロ Psyche 依存・ゼロベンダー SDK 依存** の Building Block です。

**スキーマ駆動のコントラクト定義** → **三値カタログに基づく能力交渉（プロバイダ中立投影）** → **決定論的ローカル構文修復・検証** → **型安全バインディング** を一貫して提供し、`VK.Blocks.AI` の `IVKStructuredOutputProcessor` シームを `Provided` 層として実装します。ベンダー固有の JSON Schema 変換は `AI.MEAI.{OpenAI|Google|Ollama}` が、会話ターンパイプラインとの橋渡しは `AI.Cortex` が担当します。

> **Eidos**（ギリシャ語 εἶδος: 形・本質）— LLM の非構造化出力に「形」を与えるモジュール。

---

## アーキテクチャ (Architecture)

本モジュールは **Vertical Slice Architecture（垂直スライスアーキテクチャ）** に従い、4つの独立したフィーチャースライスで構成されています。

```text
src/BuildingBlocks/AI.Eidos/
├── VKAIEidosBlock.cs                        # [BB.02] モジュールマーカー + IVKStructuredOutputProcessor 登録
├── Common/                                  # 共有基盤
│   ├── Diagnostics/
│   │   ├── VKAIEidosDiagnosticsConstants.cs # [BB.04] セマンティックトークン
│   │   └── Internal/AIEidosDiagnostics.cs   # [VKBlockDiagnostics]
│   ├── Models/                              # 共有ドメインモデル
│   │   ├── VKAIEidosResponseContract.cs     # レスポンスコントラクト
│   │   ├── VKAIEidosSchema.cs               # JSON Schema ラッパー
│   │   ├── VKAIEidosRequestArgs.cs          # リクエスト引数
│   │   ├── VKAIEidosPreparationResult.cs    # 事前準備結果
│   │   ├── IVKContractSpec.cs               # コントラクト仕様インターフェース
│   │   ├── VKTypeContractSpec.cs            # 型ベースコントラクト
│   │   ├── VKNamedContractSpec.cs           # 名前ベースコントラクト
│   │   ├── VKExplicitContractSpec.cs        # 明示的コントラクト
│   │   └── VKContractSpecFactory.cs         # コントラクト仕様ファクトリ
│   ├── Protocols/
│   │   ├── IVKOutputContractOrchestrator.cs # スタンドアロン統合コーディネータ
│   │   └── IVKSchemaFactory.cs              # スキーマ生成プロトコル
│   ├── Shared/
│   │   ├── DefaultOutputContractOrchestrator.cs
│   │   ├── EidosStructuredOutputProcessor.cs # VK.Blocks.AI IVKStructuredOutputProcessor 実装
│   │   └── JsonBlockExtractor.cs            # JSON 抽出 + O(n) ローカル構文修復
│   └── VKDynamicSchemaBuilder.cs            # フルーエント DSL ビルダー
├── Schema/                                  # スキーマ管理スライス
│   ├── SchemaFeature.cs                     # [BB.06] [VKFeature]
│   ├── VKSchemaOptions.cs                   # [BB.05] オプション
│   ├── Models/ (CompatibilityReport, EvolutionReport)
│   ├── Protocols/ (IVKSchemaResolver, IVKSchemaEvolutionAnalyzer, IVKSchemaMigrator)
│   └── Internal/ (DefaultSchemaFactory, DefaultSchemaResolver, DefaultSchemaMigrator, DefaultSchemaEvolutionAnalyzer, SchemaComposer, SchemaFingerprint)
├── Negotiation/                             # フォーマット交渉スライス
│   ├── NegotiationFeature.cs                # [BB.06] [VKFeature]
│   ├── VKNegotiationOptions.cs              # [BB.05] オプション
│   ├── Models/ (VKAIEidosProviderCapabilities)
│   ├── Protocols/ (IVKContractNegotiator, IVKContractProjector, IVKProviderCapabilityDetector)
│   └── Internal/ (DefaultContractNegotiator, DefaultContractProjector, DefaultProviderCapabilityDetector)
├── Materialization/                         # 出力具現化スライス
│   ├── MaterializationFeature.cs            # [BB.06] [VKFeature]
│   ├── VKMaterializationOptions.cs          # [BB.05] オプション
│   ├── VKMaterializationEnvelopeFactory.cs  # エンベロープ生成ファクトリ
│   ├── Models/ (Envelope, ConfidenceMetadata, ValidationResult, RetryDecision, ErrorCategory)
│   ├── Protocols/ (IVKMaterializationValidator, IVKMaterializationBinder, IVKMaterializationRepairService, IVKMaterializationRetryPolicy)
│   └── Internal/ (DefaultMaterializationValidator, DefaultMaterializationBinder, DefaultMaterializationRepairService, DefaultMaterializationRetryPolicy)
└── Streaming/                               # ストリーミング解析スライス
    ├── StreamingFeature.cs                  # [BB.06] [VKFeature]
    ├── VKStreamingOptions.cs                # [BB.05] オプション
    ├── Models/ (VKStreamingChunk, VKStreamingChunkType)
    ├── Protocols/ (IVKStreamingParser)
    └── Internal/ (DefaultStreamingParser)
```

### 実行フロー（スタンドアロン・シーム経由）

`AI.Eidos` 自身は `IVKChatEngine` を直接呼び出さず、`AI.Psyche` にも依存しません。利用側（`AI.Cortex` の会話ブリッジ、`AI.Engram`、`AI.Cognitive` 等）は `VK.Blocks.AI` の `IVKStructuredOutputProcessor`（または直接 `IVKOutputContractOrchestrator`）を通じて以下の2フェーズを実行します。

```mermaid
flowchart LR
    A["VKStructuredOutputRequest"] -->|"1. PrepareAsync"| B["Contract 解決 + 能力交渉 + 中立投影"]
    B -->|"2. 呼び出し側が IVKChatEngine.SendAsync 実行"| C["Raw LLM Response"]
    C -->|"3. Complete / Materialize"| D["抽出 + ローカル構文修復 + Schema 検証 + 型バインド"]
    D -->|"Valid"| E["VKStructuredOutputResult / VKMaterializationEnvelope<T>"]
    D -->|"Invalid"| F["Typed VKResult.Failure (+ AdvisoryCorrectivePrompt)"]
```

---

## 主な機能 (Key Features)

### 1. スキーマ駆動コントラクト (Schema-Driven Contracts)
- **型ベーススキーマ生成**: C# POCO / record 型から JSON Schema を自動生成。`[Description]`, `[JsonRequired]`, `[JsonPropertyName]` 等のメタデータを自動反映。
- **ポリモーフィック Tagged Union**: `[JsonDerivedType]` を活用した `oneOf` + `discriminator` スキーマの自動構築。
- **動的スキーマ DSL**: `VKDynamicSchemaBuilder` による実行時フルーエントスキーマ構築。
- **スキーマ合成・フィンガープリント**: 基底スキーマ + フラグメントの合成と SHA-256 フィンガープリント。

### 2. 三値カタログ能力交渉と中立投影 (Capability Negotiation & Neutral Projection)
- **`IVKAIModelCatalog` 連携**: `Supported` / `Unsupported` / `Unknown` の三値事実と明示的オーバーライドにより `StructuredOutput` / `PromptJson` を決定（モデル名接頭辞による推測を禁止）。
- **プロバイダ中立投影**: `$schema` / `$id` を除去した中立 JSON Schema を `VKChatArgs.ResponseSchema` へ設定（OpenAI 等のベンダー固有サニタイズは `AI.MEAI.OpenAI` 等で実施）。
- **Few-Shot サンプル合成**: `PromptJson` モード時に最小有効 JSON サンプルと指示文を生成。

### 3. 決定論的出力具現化 (Deterministic Materialization)
- **O(n) ローカル構文修復**: `<think>` タグ除去、Markdown コードフェンス除去、UTF-8 BOM 除去、末尾カンマ除去を LLM 再呼出なしで実行。
- **構造化バリデーション & バインディング**: Required / Type / Enum / Nested Object / Array Items / Tagged Union の検証後に、`Strict` または `Lenient` モードで DTO へバインド。
- **助言的修復プロンプト**: 検証失敗時は暗黙的リトライを行わず、`AdvisoryCorrectivePrompt` メタデータ付きの型付き `VKResult.Failure` を返却。

### 4. ストリーミング JSON 解析 & スキーマ進化分析
- **投機的クロージング**: ストリーミング途中の不完全 JSON から確定済みプロパティを暫定抽出。
- **オフライン互換性・移行支援**: `IVKSchemaEvolutionAnalyzer` および `IVKSchemaMigrator` による変更影響分析。

---

## 開始方法 (Getting Started)

```csharp
services.AddVKAIEidosBlock(builder.Configuration)
    .AddSchema(options =>
    {
        options.EnableSchemaCache = true;
        options.InjectSchemaHeader = true;
    })
    .AddNegotiation(options =>
    {
        options.DefaultPreferredMode = VKAIEidosExpressionMode.StructuredOutput;
        options.DisallowPromptJsonForComplexSchemas = true;
    })
    .AddMaterialization(options =>
    {
        options.EnableLocalSyntaxRepair = true;
        options.EnableAutoRepair = false;
        options.ToleranceMode = VKMaterializationToleranceMode.Strict;
    })
    .AddStreaming(options =>
    {
        options.EnableSpeculativeClosing = true;
    });
```
