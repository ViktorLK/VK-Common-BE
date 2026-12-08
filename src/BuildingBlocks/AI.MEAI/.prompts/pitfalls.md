# AI.MEAI Module Pitfalls

> **Maintenance**: Keep each entry 1–2 lines with a `[YYYY-MM-DD]` date. Never use ALL-CAPS headings.

## Never (Hard Pitfalls)
- `[2026-12-05]`: Never mutate properties on a shared Singleton `DelegatingChatClient` (e.g., `FunctionInvokingChatClient.MaximumIterationsPerRequest`) per request — causes concurrency races and sticky cross-request state leaks (`MEA-01`).
- `[2026-12-05]`: Never fail open in OutboundGuard middlewares (`PromptInjectionChatClient`, `PrivacyChatClient`, `PrivacyEmbeddingGenerator`) when `VKResult.IsFailure` or `Value is null`; always throw `AISecurityException` and clear `RawRepresentation` on masked content (`MEA-04`).
- `[2026-12-05]`: Never store per-request dynamic `CredentialRef` clients in a Singleton-lifetime queue (`transientClients`); bind ownership to the single attempt (`AttemptScopedChatClient`) and dispose immediately when the attempt finishes (`MEA-02`, `DNA-05`).
- `[2026-12-05]`: Never acquire the next failover leg's `IVKAICapacityLease` inside `OnRoutingUpdateAsync` before cancellation checks — defer `SelectNextCandidateAsync` to `SelectClientAsync` and always `CleanupState` on cancellation (`MEA-08`).
- `[2026-12-05]`: Never silently fall back to `_fallbackClient` or `DefaultProvider` when an explicit `serviceKey` is unconfigured or a non-NoOp `IVKAIRoutingPolicy` rejects a request (`MEA-02`, `MEA-07`, `AP.06`).
- `[2026-12-05]`: Never retry `OutcomeUnknown` transport failures (`504 GatewayTimeout`, `TimeoutException`, `VKResilienceErrors.Timeout`) or erase `OutcomeUnknown` via `ResetAttemptDiagnostics()` within an attempt (`MEA-06`, `MEA-07`).
- `[2026-12-06]`: Never pass `endpoint` as the 2nd argument to `OllamaApiClient(HttpClient, string)` (`OllamaSharp 5.5.2` expects `defaultModel`); configure `httpClient.BaseAddress` explicitly when null (`OLL-01`).
- `[2026-12-06]`: Never use `Mscc.GenerativeAI.Microsoft` 3.1.0 `GeminiEmbeddingGenerator` (posts to `:generateContent` and collapses batch inputs) or rely on `GeminiApiTimeoutException` for `HttpClient` timeouts (it wraps `TaskCanceledException` in `GeminiApiException` with `Response == null`); use `GoogleEmbeddingGenerator` and inspect `InnerException` (`GOO-01`, `GOO-03`).
- `[2026-12-06]`: Always set `GenerativeModel.UseServerSentEventsFormat = true` for Gemini streaming (`?alt=sse` + `Content-Type: application/json`), pass `RequestOptions.BaseUrl` as a `{endpoint}/{version}/{model}:{method}` template, and unconditionally overwrite `RetryMaximum`/`RetryStatusCodes` in `AdditionalProperties` (`MEG-01`, `GOO-05`, `GOO-07`).

## Decided (Working Conventions)
- `[2026-12-05]`: Scope all `IdempotencyChatClient` cache keys by `ScopeKey`/`TenantId` and include full `ChatResponseFormatJson` schemas + `CultureInfo.InvariantCulture` numeric formatting (`OR.02`, `MEA-05`).
