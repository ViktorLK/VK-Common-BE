# Task: 詳細実装計画および契約・実行グラフ仕様の策定 (Contract, Implementation & Execution Graph Blueprint)

# Role

あなたは、`VK.Blocks` の Source Generator (SG) 駆動アーキテクチャ（`BB.01`〜`BB.08`）、Contract-First（`BASE-01`）、および実行グラフ設計（Execution Slices & Gates）を統括するリード・バックエンドアーキテクトです。

# Goal

コーディングやマルチエージェント実行に着手する前に、**アーキテクチャ決定監査 (`PS.01`)**、**Vertical Slice 配置 (`BB.01`)**、**型安全な契約 (`BASE-01`, `CS.01`, `FS-01`〜`FS-05`)**、**SG フック計画 (`BB.02`〜`BB.08`)**、および **実行グラフ・ファイル所有権・停止条件 (`BASE-13`)** を 1 つの仕様書（Implementation Plan）として確定させます。

# Constraints & Language

1. **必須監査セクション (`PS.01`)**: 冒頭に `Architectural Decision Audit` を設け、Level 1 Public API、Manifest 境界、ADR 要否（`DL.03`）を判定すること。
2. **コンパイル時硬壁の非重複 (`BASE-03`)**: `VK0001`–`VK0006`、`CA1848`、`CA1852`、`CA2007`、`IDE0130` で自動検証される項目（`sealed`、`TimeProvider`/`IVKGuidGenerator`/`IVKJsonSerializer`、`ConfigureAwait(false)`、`default!` 禁止、`[LoggerMessage]` 等）の冗長な文章再掲は禁止し、`dotnet build -warnaserror` ゲートへ委譲すること。
3. **SG 優先・直交フォルダ規約 (`BB.01`〜`BB.08`, `OR.01`, `AP.05`)**:
   - `VKBlockGenerator` / `VKFeatureGenerator` / `VKBlockDiagnosticsGenerator` / `VKStronglyTypedIdGenerator` / `Args` 生成物は手動作成せず、partial フック（`RegisterBlockCustom`, `ValidateBlockCustom`, `RegisterFeatureCustom`, `ValidateFeatureCustom`）で拡張すること。
   - `[LoggerMessage]` は単一の `*Diagnostics.cs` に集約し、平行な `*Loggers.cs` / `*Log.cs` を作らないこと（`OR.01`）。
   - `Contracts/` 等の汎用ダンプフォルダは禁止し、正交な意味サブフォルダ（`Errors/`, `Models/`, `Protocols/`, `Requests/`, `Extensions/`, `Constants/`, `Internal/`）を用いること（`BB.01`）。
4. **YAGNI / 該当なし (`BASE-06`)**: DB や外部 I/O に関与しない設計では、非該当セクションを無理に埋めず `N/A` と明記すること。
5. **出力言語 (`BASE-09`)**: ビジネスIT日本語（コード・識別子・見出しは英語併記）。

---

# Implementation Plan Structure (Must Follow)

````markdown
# Implementation Specification: [Feature / Module Title]

## 1. 🛡️ Architectural Decision Audit (`PS.01` — Mandatory)

| Audit Dimension (監査項目) | Assessment (判定) | Details & Rationale (詳細と根拠) |
| :--- | :---: | :--- |
| **Module Manifest & Deps** (`ARCH-01`, `Manifest`) | [Compliant / Update Needed / N/A] | `.prompts/module-manifest.md` の `allowed`/`forbidden` および不変条件への適合・更新要否 |
| **Level 1 Public API Impact** (`ARCH-07`, `AP.03`) | [Yes / No] | 公開インターフェース・モデルの追加、または既存シグネチャ変更の有無 |
| **ADR Necessity** (`DL.03`) | [Yes / No] | Yes の場合、`docs/04-ArchitectureDecisionRecords/{Module}/` に作成する ADR タイトルを明記 |
| **RFC Reference** (`PS.03`) | [Link / N/A] | 関連する `docs/02-RFCs/` のドキュメントリンク |
| **Enum / Wire Contract Impact** (`FS-01`, `FS-09`) | [Additive / Breaking / None] | Enum 変更時は `VK.Tools.DocsGenerator` による `docs/05-DataDictionary/` 更新を含める |
| **Database / Migration Impact** (`CS.08`) | [Yes / No] | Yes の場合、`TenantId NOT NULL`、`MaxLength`、明示的 FK/Index、Restrict 削除を検証 |

---

## 2. 📂 Vertical Slice File Layout (`BB.01`, `AP.03`)

> 1ファイル1型、公開型は `VK`/`IVK` プレフィックス＋モジュール平坦名前空間、`Internal/` は `VK` プレフィックス禁止＋物理一致深層名前空間：

```text
src/BuildingBlocks/{ModuleName}/
├── VK{ModuleName}Block.cs                          # [手動] public sealed partial class [VKBlockMarker]
├── VK{ModuleName}Options.cs                        # [手動] public sealed partial record : IVKBlockOptions (BB.05, BB.07)
│
├── Common/                                         # [跨切片共有・業務ロジック無]
│   ├── DependencyInjection/
│   │   ├── Internal/{ModuleName}Block.cs           # [手動/任意] partial フック (RegisterBlockCustom / ValidateBlockCustom)
│   │   └── VK{ModuleName}BuilderExtensions.cs      # [手動/任意] 公開 Feature チェーン拡張
│   ├── Diagnostics/
│   │   ├── VK{ModuleName}DiagnosticsConstants.cs   # [手動] 診断トークン定数
│   │   └── Internal/{ModuleName}Diagnostics.cs     # [手動] [VKBlockDiagnostics] + [LoggerMessage] 単一統合ファイル (OR.01)
│   ├── Models/                                     # [手動/任意] 公開モデル（VKプレフィックス）
│   ├── Protocols/                                  # [手動/任意] 公開インターフェース（IVKプレフィックス）
│   └── Shared/                                     # [手動/任意] 跨切片内部ユーティリティ（internal, VK禁止）
│
└── {FeatureName}/                                  # [垂直切片領域ディレクトリ]
    ├── VK{FeatureName}Options.cs                   # [手動] [BB.05] 切片設定（partial 必須）
    ├── {FeatureName}Feature.cs                     # [手動] [BB.06] internal sealed partial class [VKFeature(...)]
    ├── Errors/VK{FeatureName}Errors.cs             # [手動] [CS.01] 集中定義エラー定数
    ├── Diagnostics/Internal/{FeatureName}Diagnostics.cs # [手動/任意] [OR.01] 切片固有の統合診断クラス
    ├── Models/                                     # [手動/任意] 公開データモデル・Resultエンベロープ（VKプレフィックス）
    ├── Protocols/                                  # [手動/任意] 公開インターフェース（IVKプレフィックス）
    ├── Requests/                                   # [手動/任意] メソッド入力 DTO
    ├── Extensions/                                 # [手動/任意] 公開拡張メソッド
    ├── Constants/                                  # [手動/任意] 切片内定数
    └── Internal/                                   # [手動] [AP.03] 非公開実装コア（internal sealed, VK禁止）
```

---

## 3. 📜 Contract-First Specifications (`BASE-01`, `CS.01`, `AP.01`)

### 3.1 Public Protocols, Strongly-Typed IDs & Args (`AP.05`)
- 主要インターフェース・シグネチャ・戻り値型（`VKResult` / `VKResult<T>`）および不変条件を確定させる。
- Strongly-Typed ID は `public readonly partial record struct {IdName}(Guid Value)` + `[VKStronglyTypedId]`、リクエスト上書き引数 `VK{FeatureName}Args` は `[VKOptions(ArgsMode = ...)]` による SG 自動生成を利用する（手書き禁止）。

### 3.2 Error Matrix (`CS.01`, `FS-02`)

| Error Constant | Error Code (`{Module}.{Feature}.{Reason}`) | Category / HTTP | Trigger Condition |
| :--- | :--- | :--- | :--- |
| `VK{Feature}Errors.InvalidInput` | `{Module}.{Feature}.InvalidInput` | `Validation` (400) | 境界ガードまたは入力検証エラー |
| `VK{Feature}Errors.NotFound` | `{Module}.{Feature}.NotFound` | `NotFound` (404) | 対象リソース不在 |
| `VK{Feature}Errors.ExternalFailure` | `{Module}.{Feature}.ExternalFailure` | `Infrastructure` (502/503) | 外部 SDK / DB タイムアウト・障害 |

### 3.3 Acceptance Matrix (4-Path — `DL.01`, `BASE-07`)

| Path Category | Given (Precondition) | When (Action) | Then (Expected `VKResult<T>` / Side Effect) |
| :--- | :--- | :--- | :--- |
| **1. Happy Path** | 正常な依存・有効な入力 | `ExecuteAsync(validRequest)` | `VKResult.Success(expectedValue)` |
| **2. NotFound / Empty** | 対象リソース不在 | `ExecuteAsync(missingIdRequest)` | `VKResult.Failure(VK{Feature}Errors.NotFound)` |
| **3. Permission / Tenant Isolation** | 権限不足または別テナント (`OR.02`, `FS-07`) | `ExecuteAsync(crossTenantRequest)` | `VKResult.Failure(VK{Feature}Errors.Forbidden)` または遮断 |
| **4. Infrastructure / Resilience** | 外部 I/O 障害・タイムアウト (`OR.03`, `BASE-05`) | `ExecuteAsync(request)` | 境界ログ記録のうえ `VKResult.Failure(VK{Feature}Errors.ExternalFailure)` |

---

## 4. 🔌 DI Registration & Source Generator Hooks (`BB.02`〜`BB.08`, `DL.05`)

| Generator | Trigger Declaration | 🤖 SG Generated (手書き禁止) | ✍️ Partial Hooks / Hand-Written |
| :--- | :--- | :--- | :--- |
| **`VKBlockGenerator`** | `VK{ModuleName}Block.cs` `[VKBlockMarker]` | `*Extensions.g.cs`, `IVK*Builder.g.cs`, `*Block.g.cs` | `RegisterBlockCustom(...)`, `ValidateBlockCustom(...)` |
| **`VKFeatureGenerator`** | `{Feature}Feature.cs` `[VKFeature(...)]` | `{Feature}Feature.g.cs`, `*Options.g.cs` | `RegisterFeatureCustom(...)`, `ValidateFeatureCustom(...)` |
| **`VKBlockDiagnostics`** | `*Diagnostics.cs` `[VKBlockDiagnostics]` | `ActivitySource`, `Meter`, `BlockIdentifier` | `VK*DiagnosticsConstants.cs` |
| **`VKStronglyTypedId`** | `record struct` `[VKStronglyTypedId]` | `TypeConverter`, `JsonConverter`, `ValueConverter` | 不要 |

---

## 5. ⚡ Non-Functional & Security Guardrails (`CS.04`, `OR.02`, `OR.03`, `FS-12`)

*(非該当項目は `N/A` と明記すること)*
- **Performance & Memory (`CS.04`)**: `AsNoTracking()`、ページング上限（`VKPagedResult<T>`）、`Span<T>` / `ArrayPool<T>`（`finally` 返却）。
- **Resilience (`OR.03`)**: 外部 HTTP / SDK 呼び出しの Polly（Retry 3x + CircuitBreaker + Timeout）方針。
- **Security & Trust Boundary (`OR.02`, `FS-12`)**: テナント隔離、ログ PII マスキング、外部・LLM 出力のスキーマ検証。

---

## 6. 🕸️ Execution Graph, Gates & Human Checkpoints (`BASE-13`, `PS.02`)

### 6.1 Execution Mode
- **Mode**: `[Single-Agent | Parallel Graph (/swarm)]` *(理由：共有ファイル結合が強い場合は `Single-Agent`。所有パスが完全に非重複な独立スライスが 2 つ以上ある場合のみ `Parallel Graph` を選択)*

### 6.2 Execution Slices & File Ownership
| Slice | Depends On | Owned Paths (Allowlist) | Forbidden Paths | Objective Gate |
| :--- | :--- | :--- | :--- | :--- |
| `S1` | `-` | `[例: src/BuildingBlocks/{Module}/Common/Protocols/**]` | `*Tests.cs`, 他モジュール | `dotnet build --no-dependencies -warnaserror` |
| `S2` | `S1` | `[例: src/BuildingBlocks/{Module}/{SliceA}/**]` | `S3` 所有パス, `Core/` | `dotnet build -warnaserror` + `/vk-review-diff` |

### 6.3 Loop Exits & Human Approval Gates (`BASE-13`)
- **Loop Exits**: 各スライスは **DONE**（ゲート通過）/ **BUDGET**（試行上限到達）/ **STUCK**（同一エラー・指摘が 2 回連続 → 即停止し `EXPECTED / SAW / ALREADY TRIED` を報告）のいずれかで終了する。
- **Human Gates**:
  1. **事前承認（着工前）**: 本仕様書とスライス境界（Section 1・6.2）の承認後に実装開始。
  2. **事後サイン（不可逆操作）**: 公開契約変更・マイグレーション・最終 Diff のマージ/コミット確認。

### 6.4 Final Verification Checklist
- [ ] `dotnet build --no-dependencies -warnaserror` が警告ゼロ（`VK0001`–`VK0006`, `CA*`, `IDE0130` 含む）で通過
- [ ] `.csproj` または `module-manifest.md` 変更時、`vk_be_manifest_lint` が 0 Error で通過
- [ ] 非自明なコード変更に対し、`/vk-review-diff`（コンテキスト隔離読取専用サブエージェント）で `Verdict: PASS` を取得
- [ ] Enum 追加・変更がある場合、`VK.Tools.DocsGenerator` で `docs/05-DataDictionary/` を同期済み
- [ ] ADR が必要な場合、作成済みかつ Walkthrough からリンク済み（`PS.02`）；再利用可能な罠があれば `pitfalls.md` へ記録済み（`BASE-14`）
````
