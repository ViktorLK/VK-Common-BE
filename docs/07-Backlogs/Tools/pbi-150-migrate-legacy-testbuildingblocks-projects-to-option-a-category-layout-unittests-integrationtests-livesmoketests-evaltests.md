---
id: '#150'
title: Migrate legacy test/BuildingBlocks projects to Option A category layout (UnitTests / IntegrationTests / LiveSmokeTests / EvalTests)
module: Tools
category: debt
parent: 
legacy_id: 
type: debt
priority: P2
status: todo
sprint: 
points: 5
rank: 
started: 
carry_over_count: 0
ready: true
estimate: 
created: 2026-12-10
closed: 
refs:
  rules:
  - DL.01
  - ARCH-04
  - BASE-03
  docs: []
commits: []
---
# Task: Migrate legacy test/BuildingBlocks projects to Option A category layout (UnitTests / IntegrationTests / LiveSmokeTests / EvalTests)
**ID**: #150
**Target**: `/test/BuildingBlocks, /test/Tools, /src/Testing, /test/UnitTests, /test/IntegrationTests, /test/LiveSmokeTests, /test/EvalTests, /VK-Common-BE.sln`
**Ref**: DL.01, ARCH-04, BASE-03

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
### Problem / Context
Legacy test projects under `/test/BuildingBlocks/` mix UnitTests, IntegrationTests, and real-LLM tests in a flat folder, making per-category `Directory.Build.props` governance, CI separation, and strict non-skipping live smoke gates fragile.

### Proposed Changes
- Adopt Option A category hierarchy: `/test/UnitTests/`, `/test/IntegrationTests/`, `/test/LiveSmokeTests/`, and `/test/EvalTests/` with category-level `Directory.Build.props` inheriting the root `Directory.Build.props`.
- Use `/test/IntegrationTests/AI.Cortex.IntegrationTests` and `/test/LiveSmokeTests/AI.Decisions.LiveSmokeTests` as the reference template.
- Move `/test/Tools/Testing/*` (`VK.Blocks.Testing.*`) to `/src/Testing/*` (pack-ready structure), consolidate `<IsPackable>false</IsPackable>` in `/src/Testing/Directory.Build.props` (removing per-project `<IsPackable>true</IsPackable>` so NuGet publishing remains disabled until explicitly opted in), and enforce unidirectional dependencies (`test/*` → `src/Testing/*` → `src/BuildingBlocks/*`; `src/BuildingBlocks/*` must never reference `src/Testing/*`).
- Move `/test/Tools/SourceGenerators/VK.Tools.SourceGenerators.UnitTests` into `/test/UnitTests/`, retiring the legacy `/test/Tools/` directory.
- Update `/test/IntegrationTests/Directory.Build.props`, `/test/LiveSmokeTests/Directory.Build.props`, and future category props to reference `/src/Testing/Core/VK.Blocks.Testing.Core.csproj` once moved.
- Migrate remaining `/test/BuildingBlocks/*` test projects into their respective category folders, update `VK-Common-BE.sln`, and verify CI/test scripts and `dotnet build` / `dotnet test` pass.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `/test/BuildingBlocks, /test/Tools, /src/Testing, /test/UnitTests, /test/IntegrationTests, /test/LiveSmokeTests, /test/EvalTests, /VK-Common-BE.sln`
- **Reference**: DL.01, ARCH-04, BASE-03

## ✅ DoD (Definition of Done)
- [ ] Migrate legacy test/BuildingBlocks projects to Option A category layout (UnitTests / IntegrationTests / LiveSmokeTests / EvalTests)
- [ ] `dotnet build -warnaserror` がエラー・警告ゼロで通る (`verifyBuild: true`)
- [ ] 振る舞いの変更に対するテストの追加・更新、全パス通過 (`DL.01`, `BASE-07`)
- [ ] 新規の Type A ルール違反がないこと (`CS.01`, `CS.06`, `OR.01`, `AP.01`)
- [ ] 未追跡の裸の `// TODO` がないこと（残存負債は PBI 化済み） (`DL.02`, `DL.04`)
- [ ] 公開契約またはアーキテクチャパターン変更時の ADR 作成・更新 (`DL.03`)
- [ ] Commit メッセージに `[#NNN]` が含まれ、main にマージ済み