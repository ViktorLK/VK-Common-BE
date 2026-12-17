# ADR-021: Direct Immutable Options Injection via BlockOptionsFactory Delegation

- **Status**: ✅ Accepted
- **Date**: 2026-12-03
- **Deciders**: Architecture Team
- **Technical Story**: Core DependencyInjection / Options Pattern (`AP.04`)

---

## 1. Context (背景)

`VK.Blocks.Core` では、不変レコード（`sealed record` + `init`）と関数型変換（`Func<TOptions, TOptions>` + `with` 式）による構成管理（[ADR-016](./adr-016-functional-options-transformation-for-immutable-building-blocks.md)）、および二重バインディング排除と `services.Replace` による決定論的な `IOptionsFactory<TOptions>` 登録（[ADR-017](./adr-017-options-registration-robustness-and-double-binding-elimination.md)）を確立してきた。

しかし、BuildingBlock 内の各サービスおよび Source Generator が生成するコンストラクタでは、依然として `IOptions<VKXxxOptions>` や `IOptionsSnapshot<VKXxxOptions>` を注入して `.Value` をアンラップする記述が残存していた。一方で、DI 登録時には `AddVKBlockOptions<TOptions>` による直接の `TOptions` シングルトンと `IOptions<TOptions>` の二重登録を行っていたため、構成の解決経路を統一し、サービス側の不要なラッパー依存を排除する必要が生じた。

---

## 2. Problem Statement (問題定義)

1. **不要なラッパー依存とボイラープレート**:
   BuildingBlock の Options は起動時にバインド・変換される不変レコードであるにもかかわらず、サービス側が `IOptions<VKXxxOptions>` や `IOptionsSnapshot<VKXxxOptions>` を受け取り、コンストラクタ内で毎回 `VKGuard.NotNull(options).Value` を取り出す冗長なコードと `Microsoft.Extensions.Options` への不要な依存が発生していた。
2. **直接注入とバリデーション経路の整合性**:
   直接 `TOptions` シングルトンを単純な `ImplementationInstance` として登録した場合、`IOptions<TOptions>` パイプライン（`BlockOptionsFactory<TOptions>.Create()` および `IValidateOptions<TOptions>`）を経由せずにインスタンスが解決されるリスクがある。
3. **構成時（Configuration-Time）同期参照との両立**:
   `GetVKBlockOptions<TOptions>()` / `GetVKServiceInstance<TService>()` による DI 登録フェーズでの同期的な Options 参照を維持しつつ、実行時の DI 解決は必ず `BlockOptionsFactory<TOptions>` を通す仕組みが必要であった。

---

## 3. Decision (決定事項)

1. **`BlockOptionsRegistry<TOptions>` と `BlockOptionsFactory<TOptions>` への委譲**:
   - `AddVKBlockOptions<TOptions>`（通常版および `key` 指定版）は、バインド・変換済みの不変インスタンスを `BlockOptionsRegistry<TOptions>`（非制約参照用の `IBlockOptionsRegistry<TOptions>` を実装）に格納する。これにより、構成時の同期参照（`GetVKServiceInstance<TService>()`）をリフレクションなしで維持する。
   - 直接の `TOptions` シングルトン登録は `sp.GetRequiredService<IOptions<TOptions>>().Value` に委譲し、Keyed 版（`AddKeyedSingleton<TOptions>`）は `sp.GetRequiredService<IOptionsMonitor<TOptions>>().Get((string)serviceKey!)` に委譲する。これにより、直接注入および `[FromKeyedServices]` 注入のいずれの経路でも必ず `BlockOptionsFactory<TOptions>.Create()` が呼ばれ、登録されたすべての `IValidateOptions<TOptions>` が実行される。
2. **BuildingBlock サービスにおける直接 `VKXxxOptions` 注入の義務化（`AP.04`）**:
   - BuildingBlock のサービスは `IOptions<VKXxxOptions>` や `IOptionsSnapshot<VKXxxOptions>` ではなく、`VKXxxOptions`（Keyed の場合は `[FromKeyedServices("key")] VKXxxOptions`）を**直接注入**しなければならない。
3. **`IOptionsMonitor<T>` の例外スコープ**:
   - `IOptionsMonitor<T>` の使用は、動的な名前付き／Keyed マルチインスタンス参照、または外部フレームワーク基底クラス（例: `AuthenticationHandler<T>`）が要求する場合にのみ限定する。

---

## 4. Alternatives Considered (代替案の検討)

### Option 1: 従来通り `IOptions<VKXxxOptions>` / `IOptionsSnapshot<VKXxxOptions>` の注入を継続する
- **Approach**: すべての BuildingBlock サービスで `IOptions<T>` を受け取り、`.Value` で不変レコードを取り出す。
- **Rejected Reason**: 不変・起動時確定の Options に対して可変／再読み込み可能なラッパーを要求することになり、設計意図と矛盾する。また、各サービスと Source Generator に不要な `.Value` ボイラープレートと `Microsoft.Extensions.Options` 依存を残すため却下。

### Option 2: `TOptions` を `ImplementationInstance` として直接 DI 登録し、`BlockOptionsFactory` 委譲を行わない
- **Approach**: `services.TryAddSingleton(options)` でインスタンスを直接登録し、`IOptions<T>` とは独立させる。
- **Rejected Reason**: `TOptions` が `BlockOptionsFactory<TOptions>.Create()` をバイパスするため、`IValidateOptions<TOptions>` による検証が直接解決時に実行されないリスクが残る。単一の検証・生成経路を維持するため却下。

---

## 5. Consequences & Mitigation (結果と緩和策)

- **Positive**:
  - BuildingBlock サービスのコンストラクタが簡潔になり、`Microsoft.Extensions.Options` への不要な結合が排除される。
  - 直接 `VKXxxOptions` 注入と `[FromKeyedServices]` 注入の双方が `BlockOptionsFactory<TOptions>.Create()` を経由するため、`IValidateOptions<TOptions>` の実行が一貫して保証される。
  - `IBlockOptionsRegistry<TOptions>` により、DI 構成フェーズの同期的 Options 取得（`GetVKBlockOptions<TOptions>()`）もゼロリフレクションのまま維持される。
- **Negative / Trade-offs**:
  - 既存の BuildingBlock サービスおよび Source Generator 出力（`BlockOptionsProviderEmitter`, `FeatureOptionsProviderEmitter` 等）を `IOptions<T>` から直接 `VKXxxOptions` 注入へ移行する作業が発生する。
- **Mitigation**:
  - `AP.04` ルールおよび標準ドキュメント（`/docs/01-Standards/02-ap-architecture-patterns.md`）を更新し、Source Generator と各 BuildingBlock を段階的に統一する。

---

## 6. Implementation & Security (実装詳細とセキュリティ考察)

- **ライフサイクルと検証**: `AddVKBlockOptions<TOptions>` は `ValidateDataAnnotations().ValidateOnStart()` を登録し、起動時に Fail-Fast 検証を行う。さらに `BlockOptionsFactory<TOptions>.Create()` が `IValidateOptions<TOptions>` をすべて評価し、失敗時は `OptionsValidationException` を送出するため、不正な構成のままサービスが解決・稼働することを防ぐ。
- **構成時参照**: `VKBlockQueryExtensions.GetVKServiceInstance<TService>()` は `IBlockOptionsRegistry<TService>` を通じて `Options.DefaultName` の事前バインド済みインスタンスを取得するため、構成中の検証・依存チェックでも不変かつ変換済みの最新値が参照される。
