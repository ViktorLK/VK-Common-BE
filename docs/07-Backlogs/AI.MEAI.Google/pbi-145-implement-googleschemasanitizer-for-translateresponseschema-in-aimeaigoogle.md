---
id: '#145'
title: Implement GoogleSchemaSanitizer for TranslateResponseSchema in AI.MEAI.Google
module: AI.MEAI.Google
category: feature
parent: 
legacy_id: 
type: feature
priority: P1
status: todo
sprint: 
points: 3
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-12-01
closed: 
refs:
  rules: []
  docs:
  - /docs/06-AuditReports/AI.Eidos/AI.Eidos_20261201.md
commits: []
---
# Task: Implement GoogleSchemaSanitizer for TranslateResponseSchema in AI.MEAI.Google
**ID**: #145
**Target**: `src/BuildingBlocks/AI.MEAI.Google/Common/Shared/GoogleProviderAdapter.cs`
**Ref**: /docs/06-AuditReports/AI.Eidos/AI.Eidos_20261201.md

## 📝 Description
### 1. Problem / Context (現状の課題と背景)
Implement TranslateResponseSchema (GoogleSchemaSanitizer) in src/BuildingBlocks/AI.MEAI.Google/Common/Shared/GoogleProviderAdapter.cs so provider-neutral JSON Schemas emitted by AI.Eidos (including oneOf/discriminator, $schema/$id, nullable union types, and $ref) are safely translated for Gemini Structured Outputs. Prioritized ahead of AI.MEAI.Ollama per Eidos architecture audit Decision 7.

### 2. Proposed Changes (具体的な改修方針)
- **Target**: `src/BuildingBlocks/AI.MEAI.Google/Common/Shared/GoogleProviderAdapter.cs`
- **Reference**: /docs/06-AuditReports/AI.Eidos/AI.Eidos_20261201.md

## ✅ DoD (Definition of Done)
- [ ] Implement GoogleSchemaSanitizer for TranslateResponseSchema in AI.MEAI.Google
- [ ] 子 Story / Task に分解完了（各子 PBI の parent に本 ID を指定）
- [ ] 承認済み RFC ドキュメント（`docs/02-RFCs/`）の紐付け確認