# VK.Blocks.AI.Eidos

[![.NET 10](https://img.shields.io/badge/.NET-10.0-blue.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

## はじめに (Introduction)

`VK.Blocks.AI.Eidos` は、LLM（大規模言語モデル）の応答出力を **構造化された型安全なドメインオブジェクト** へ変換するための、**ゼロ I/O・ゼロ Psyche 依存・ゼロベンダー SDK 依存** の Building Block です。

**スキーマ駆動のコントラクト定義** → **三値カタログに基づく能力交渉（プロバイダ中立投影）** → **決定論的ローカル構文修復・検証** → **型安全バインディング** を一貫して提供し、`VK.Blocks.AI` の `IVKStructuredOutputProcessor` シームを `Provided` 層として実装します。ベンダー固有の JSON Schema 変換は `AI.MEAI.{OpenAI|Google|Ollama}` が、会話ターンパイプラインとの橋渡しは `AI.Cortex` が担当します。

> **Eidos**（ギリシャ語 εἶδος: 形・本質）— LLM の非構造化出力に「形」を与えるモジュール。

---

## アーキテクチャ (Architecture)

本モジュールは **Vertical Slice Architecture（垂直スライスアーキテクチャ）** に従い、4つの既定スライスと1つのオプトインスライス（`PromptJson`）で構成されています。

```text
src/BuildingBlocks/AI.Eidos/
├── VKAIEidosBlock.cs                        # [BB.02] モジュールマーカー + IVKStructuredOutputProcessor 登録
├── Common/                                  # 共有基盤
│   ├── DependencyInjection/VKAIEidosBuilderExtensions.cs
│   ├── Diagnostics/
│   │   ├── VKAIEidosDiagnosticsConstants.cs # [BB.04] セマンティックトークン
│   │   └── Internal/AIEidosDiagnostics.cs   # [VKBlockDiagnostics]
│   ├── Errors/VKAIEidosErrors.cs
│   ├── Models/                              # 共有ドメインモデル
│   │   ├── VKAIEidosResponseContract.cs     # レスポンスコントラクト
│   │   ├── VKAIEidosSchema.cs               # JSON Schema ラッパー
│   │   ├── VKAIEidosExpressionMode.cs       # 表現モード列挙型
│   │   ├── VKAIEidosRequestArgs.cs          # リクエスト引数
│   │   ├── VKAIEidosPreparationResult.cs    # 事前準備結果
│   │   ├── VKTypeContractSpec.cs            # 型ベースコントラクト
│   │   ├── VKNamedContractSpec.cs           # 名前ベースコントラクト
│   │   ├── VKExplicitContractSpec.cs        # 明示的コントラクト
│   │   └── VKContractSpecFactory.cs         # コントラクト仕様ファクトリ
│   ├── Protocols/
│   │   ├── IVKContractSpec.cs               # コントラクト仕様マーカー
│   │   ├── IVKExpressionModeProjector.cs    # キー付きモード別プロジェクタ戦略
│   │   └── IVKOutputContractOrchestrator.cs # スタンドアロン統合コーディネータ
│   └── Shared/
│       ├── BoundedCache.cs                  # スレッドセーフ有界 LRU キャッシュ
│       ├── DefaultOutputContractOrchestrator.cs
│       ├── EidosStructuredOutputProcessor.cs # VK.Blocks.AI IVKStructuredOutputProcessor 実装
│       ├── JsonBlockExtractor.cs            # JSON 抽出 + O(n) ローカル構文修復
│       └── SchemaFingerprint.cs             # SHA-256 構造フィンガープリント
├── Schema/                                  # スキーマ管理スライス
│   ├── SchemaFeature.cs                     # [BB.06] [VKFeature]
│   ├── VKSchemaOptions.cs                   # [BB.05] オプション
│   ├── VKDynamicSchemaBuilder.cs            # フルーエント DSL ビルダー
│   ├── Models/ (VKSchemaFragment)
│   ├── Protocols/ (IVKSchemaFactory, IVKSchemaResolver)
│   └── Internal/ (DefaultSchemaFactory, DefaultSchemaResolver, SchemaComposer)
├── Negotiation/                             # フォーマット交渉・ネイティブ投影スライス
│   ├── NegotiationFeature.cs                # [BB.06] [VKFeature]
│   ├── VKNegotiationOptions.cs              # [BB.05] オプション
│   ├── Models/ (VKNegotiationCapabilities, VKNegotiationResult, VKNegotiationProjection)
│   ├── Protocols/ (IVKContractNegotiator, IVKContractProjector, IVKProviderCapabilityDetector)
│   └── Internal/ (DefaultContractNegotiator, DefaultContractProjector, DefaultProviderCapabilityDetector, StructuredOutputProjector)
├── PromptJson/                              # オプションの Prompt JSON 投影スライス (RegisterByDefault = false)
│   ├── PromptJsonFeature.cs                 # [BB.06] [VKFeature]
│   ├── VKPromptJsonOptions.cs               # [BB.05] オプション
│   └── Internal/ (PromptJsonProjector, PromptJsonConstants)
├── Materialization/                         # 出力具現化スライス
│   ├── MaterializationFeature.cs            # [BB.06] [VKFeature]
│   ├── VKMaterializationOptions.cs          # [BB.05] オプション
│   ├── Models/ (VKMaterializationEnvelope, VKMaterializationMetadata, ValidationResult, ErrorCategory, ToleranceMode)
│   ├── Protocols/ (IVKMaterializationValidator, IVKMaterializationBinder)
│   └── Internal/ (DefaultMaterializationValidator, DefaultMaterializationBinder)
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
    D -->|"Invalid"| F["Typed VKResult.Failure"]
```

---

## 主な機能 (Key Features)

### 1. スキーマ駆動コントラクト (Schema-Driven Contracts)
- **型ベーススキーマ生成**: C# POCO / record 型から JSON Schema を自動生成。`[Description]`, `[JsonRequired]`, `[JsonPropertyName]` 等のメタデータを自動反映。
- **ポリモーフィック Tagged Union**: `[JsonDerivedType]` を活用した `oneOf` + `discriminator` スキーマの自動構築。
- **動的スキーマ DSL**: `VKDynamicSchemaBuilder` による実行時フルーエントスキーマ構築。
- **スキーマ合成・フィンガープリント**: 基底スキーマ + フラグメントの合成と SHA-256 フィンガープリント。

### 2. 三値カタログ能力交渉とプラガブルな投影 (Explicit Opt-In Negotiation & Optional PromptJson)
- **`IVKAIModelCatalog` 連携**: `Supported` / `Unsupported` / `Unknown` の三値事実と明示的オーバーライドにより能力を検証（モデル名接頭辞による推測を禁止）。`PromptJson` への暗黙的な自動フォールバックは行わず、`StructuredOutput` 指定時に `Unsupported` の場合は即座に型付き `VKResult.Failure` を返却。
- **キー付き投影戦略の分離**: 既定の `Negotiation` スライスは `StructuredOutput` 投影（`$schema` / `$id` を除去した中立 JSON Schema の `VKChatArgs.ResponseSchema` 設定）のみを登録し、`PromptJson` 投影は独立したオプトインスライス（`AddVKPromptJson()`）として分離。

### 3. 決定論的出力具現化 (Deterministic Materialization)
- **O(n) ローカル構文修復 (`Lenient` モード)**: `<think>` タグ除去、Markdown コードフェンス除去、UTF-8 BOM 除去、末尾カンマ除去を LLM 再呼出なしで実行（`Strict` モードは非改変）。
- **構造化バリデーション & バインディング**: Required / Type / Enum / Nested Object / Array Items / `$ref` / Tagged Union の検証後に、`Strict` または `Lenient` モードで DTO へバインド。

### 4. ストリーミング JSON 解析
- **インクリメンタル・ストリーミング解析 (`ParseStreamAsync`)**: 有界バッファ（`MaxBufferLength`）と UTF-16 サロゲート境界保護を備え、完全な検証成功まで `IsProvisional = true` として暫定チャンクを返却。

---

## 開始方法 (Getting Started)

```csharp
services.AddVKAIEidosBlock(builder.Configuration)
    .AddVKSchema(options => options with
    {
        EnableSchemaCache = true,
        InjectSchemaHeader = true
    })
    .AddVKNegotiation(options => options with
    {
        DefaultPreferredMode = VKAIEidosExpressionMode.StructuredOutput
    })
    .AddVKMaterialization(options => options with
    {
        AutoExtractMarkdownJson = true,
        ToleranceMode = VKMaterializationToleranceMode.Strict
    })
    .AddVKStreaming(options => options with
    {
        EnableSpeculativeClosing = true,
        MaxBufferLength = 262_144
    });
    // PromptJson モードを明示的に利用する場合のみ追加:
    // .AddVKPromptJson();
```
