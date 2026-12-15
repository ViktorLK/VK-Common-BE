---
id: '#154'
title: 'SG: Support order-independent Options transform composition and fail-fast on Enabled conflict'
module: Core
category: feature
parent: 
legacy_id: 
type: feature
priority: P2
status: todo
sprint: 
points: 
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-15
closed: 
refs:
  rules:
  - ARCH-05
  - ARCH-08
  - AP.04
  - BB.03
  - BB.05
  - BB.06
  - CS.07
  - BASE-03
  - BASE-04
  docs: []
commits: []
---
# Task: SG: Support order-independent Options transform composition and fail-fast on Enabled conflict
**ID**: #154
**Target**: `src/Tools/SourceGenerators/DependencyInjection/Emitters/`
**Ref**: ARCH-05, ARCH-08, AP.04, BB.03, BB.05, BB.06, CS.07, BASE-03, BASE-04

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
### Problem
Currently, Source-Generated `Feature.Register(builder, transform)` (in `FeatureAnchorEmitter.cs`) checks `if (IsVKFeatureRegistered) return builder;` before inspecting `transform`. When a caller invokes `AddVK*BlockWithDefaultFeatures()` or `AddVK*DefaultFeatures()` first and later calls `AddVK*Feature(o => o with { ... })`, the subsequent non-null `transform` is **silently dropped**. This causes order-dependent registration bugs (violating `ARCH-05`) and silent fail-open risks for security/compliance features (e.g., Privacy, Injection, ContentModeration).

### Design & Requirements
1. **Explicit Precedence Contract (`AP.04`, `BB.05`)**:
   - Define and preserve strict option precedence: `Record Defaults < appsettings.json (IConfiguration binding) < Code transform1 < Code transform2`.
2. **Eliminate Silent Drop & Support Immutable `transform` Composition**:
   - When `IsVKFeatureRegistered` is `true` and `transform is null` (e.g., parameterless call from `AddVK*DefaultFeatures()`): return `builder` idempotently (no-op).
   - When `IsVKFeatureRegistered` is `true` and `transform is not null`:
     - Retrieve the already-bound immutable `VK*Options` singleton instance from `IServiceCollection` (preserving `appsettings.json` binding and any prior `transform`).
     - Compute `var updated = transform(current);`.
     - Replace the `VK*Options` singleton descriptor in `IServiceCollection` with `updated` and re-run option validation (`ValidateFeatureCustom`).
3. **Fail-Fast on `IVKToggleableBlockOptions.Enabled` Conflict (Static DI Integrity)**:
   - Do NOT use deferred factory registration (which breaks static DI graph and `ValidateOnBuild`).
   - If the Feature implements `IVKToggleableBlockOptions` and `updated.Enabled != current.Enabled` on a subsequent registration call, throw an explicit `InvalidOperationException` at startup (e.g., instructing the caller to place the `Enabled`-changing `transform` before `AddVK*DefaultFeatures()`, or configure `Enabled` in `appsettings.json`).
4. **Apply Consistently to Block-Level Registration**:
   - Audit `BlockRegistrationEmitter.cs` for the same silent-drop behavior when `AddVK*Block(config, transform)` is called multiple times, and apply the same composition + `Enabled`-conflict fail-fast rule.

### Verification
- Unit tests in SourceGenerator / DI tests covering:
  1. `DefaultFeatures()` followed by `AddVK*Feature(o => o with { Prop = X })` preserves `appsettings.json` values AND applies `Prop = X`.
  2. Two chained `transform` calls compose in order (`transform1` then `transform2`).
  3. Changing `Enabled` after registration throws `InvalidOperationException` at startup.
  4. Calling `AddVK*Feature()` (null transform) after `AddVK*Feature(transform)` does NOT overwrite the custom options.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `src/Tools/SourceGenerators/DependencyInjection/Emitters/`
- **Reference**: ARCH-05, ARCH-08, AP.04, BB.03, BB.05, BB.06, CS.07, BASE-03, BASE-04

## ✅ DoD (Definition of Done)
- [ ] SG: Support order-independent Options transform composition and fail-fast on Enabled conflict
- [ ] 子 Story / Task に分解完了（各子 PBI の parent に本 ID を指定）
- [ ] 承認済み RFC ドキュメント（`docs/02-RFCs/`）の紐付け確認