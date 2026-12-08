namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Diagnostic constants for VK.Blocks.AI.Eidos.
/// Governed by [BB.04] Diagnostics Blueprint and [EID-09] low-cardinality telemetry.
/// </summary>
public static class VKAIEidosDiagnosticsConstants
{
    public const string SystemName = "VK.Blocks.AI.Eidos";

    // Activity Tracing Names
    public const string NegotiationActivity = "Eidos.Negotiation";
    public const string ValidationActivity = "Eidos.Validation";
    public const string BindingActivity = "Eidos.Binding";
    public const string ProjectionActivity = "Eidos.Projection";

    // Metric Instrument Names
    public static class Metrics
    {
        public const string NegotiationMode = "ai.eidos.contract.negotiation_mode_total";
        public const string ValidationErrors = "ai.eidos.contract.validation_errors_total";
        public const string ValidationDuration = "ai.eidos.contract.validation_duration_ms";
        public const string BindingErrors = "ai.eidos.contract.binding_errors_total";
    }

    // Low-cardinality Semantic Attribute / Tag Keys
    public static class Tags
    {
        public const string ContractName = "eidos.contract_name";
        public const string ContractVersion = "eidos.contract_version";
        public const string Mode = "eidos.negotiation.mode";
        public const string ErrorCategory = "eidos.validation.error_category";
        public const string ErrorCode = "eidos.binding.error_code";
        public const string IsValid = "eidos.validation.is_valid";
    }
}
