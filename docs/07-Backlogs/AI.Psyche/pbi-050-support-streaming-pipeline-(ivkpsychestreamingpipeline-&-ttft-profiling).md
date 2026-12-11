---
id: '#050'
title: Support Streaming Pipeline & Tapestry (IVKPsycheStreamingPipeline & TTFT Profiling)
module: AI.Psyche
category: debt
parent: 
legacy_id: AI.PSYCHE-001
type: debt
priority: P1
status: dropped
sprint: 
points: 
rank: 
started: 
carry_over_count: 0
ready: false
estimate: 
created: 2026-05-01
closed: 2026-12-09
refs:
  rules:
  - BB.01
  - CS.03
  docs: []
commits: []
---
# Task: Support Streaming Pipeline & Tapestry (IVKPsycheStreamingPipeline & TTFT Profiling)
**ID**: #050 *(Legacy: AI.PSYCHE-001)*
**Status**: 🔴 High | #Debt
**Target**: `src/BuildingBlocks/AI.Psyche/Pipeline`
**Ref**: BB.01, CS.03

## 📝 Description
Establish the streaming execution pipeline (Streaming Tapestry) in AI.Psyche by introducing IVKPsycheStreamingPipeline (or ExecuteStreamingAsync), connecting to IVKChatEngine.SendStreamingAsync, and integrating stream-level lifecycle events (TTFT profiling, Echo conversation accumulation, and stream cancellation).

## ✅ DoD (Definition of Done)
- [ ] Support Streaming Pipeline & Tapestry (IVKPsycheStreamingPipeline & TTFT Profiling)
- [ ] **Assess if an ADR is required (DL.03)**
- [ ] Verify changes
- [ ] Run tests

> **Status Change Note (2026-12-09)**: Basic plain-text streaming (ExecuteStreamingAsync, TTFT profiling, and EchoSave) is already implemented in DefaultPsychePipelineExecutor. Remaining structured-output streaming pipeline work is consolidated into #146.
