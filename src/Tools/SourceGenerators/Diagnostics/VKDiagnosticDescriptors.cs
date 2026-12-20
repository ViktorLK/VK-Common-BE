using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.Diagnostics;

/// <summary>
/// Central registry of all diagnostic descriptors used by VK.Blocks Generators and Analyzers.
/// </summary>
/// <remarks>
/// Global VK Diagnostic ID Allocation:
/// <list type="bullet">
/// <item><description><c>VK0001</c>–<c>VK0999</c>: <c>VK.Tools.Analyzers</c> (General architecture &amp; code governance: AP.01, CS.03, CS.06, etc.)</description></item>
/// <item><description><c>VK1000</c>–<c>VK1099</c>: <c>VK.Tools.SourceGenerators</c> — Observability (OR.01, BB.04)</description></item>
/// <item><description><c>VK1100</c>–<c>VK1199</c>: <c>VK.Tools.SourceGenerators</c> — Domain / Enum Governance</description></item>
/// <item><description><c>VK1200</c>–<c>VK1299</c>: <c>VK.Tools.SourceGenerators</c> — Authentication</description></item>
/// <item><description><c>VK1300</c>–<c>VK1399</c>: <c>VK.Tools.SourceGenerators</c> — AI / Intent Contracts</description></item>
/// <item><description><c>VK2000</c>–<c>VK2999</c>: <c>VK.Tools.SourceGenerators</c> — Persistence</description></item>
/// <item><description>Legacy reserved (do not reuse): <c>VK001</c> (<c>VKDiagnostics.TypeMustBePartialRule</c>), <c>VKCORE001</c> (<c>VKValueStringBuilderUsingAnalyzer</c>)</description></item>
/// </list>
/// </remarks>
public static class VKDiagnosticDescriptors
{
    private const string Category = $"{VKBlocksConstants.VKBlocksPrefix}.Observability";

    /// <summary>
    /// VK1001: Missing observability metrics recording.
    /// Triggered when an authorization handler doesn't call RecordEvaluation.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingObservabilityMetrics = new(
        id: "VK1001",
        title: "Missing observability metrics recording",
        messageFormat: "Authorization handler '{0}' is missing metrics recording. Call 'Stopwatch.RecordEvaluation()' to comply with OR.01.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "OR.01 requires all authorization handlers to record decision results and evaluation duration for metrics and tracing.");

    /// <summary>
    /// VK1002: Missing evaluation timing measurement.
    /// Triggered when an authorization handler doesn't use Stopwatch to track duration.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingStopwatchUsage = new(
        id: "VK1002",
        title: "Missing evaluation timing measurement",
        messageFormat: "Authorization handler '{0}' is missing Stopwatch timing. Call 'Stopwatch.StartNew()' before evaluation to comply with OR.01.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "OR.01 requires all authorization handlers to record evaluation duration for performance monitoring.");

    /// <summary>
    /// VK1010: Duplicate EventId detected across LoggerMessage declarations.
    /// </summary>
    public static readonly DiagnosticDescriptor DuplicateEventId = new(
        id: "VK1010",
        title: "Duplicate EventId detected",
        messageFormat: "Duplicate EventId '{0}' detected on method '{1}'. EventId '{0}' was already declared on '{2}'.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "OR.01 and BB.04 require every log event within a module to have a unique EventId to prevent telemetry collisions.");

    private const string EnumCategory = $"{VKBlocksConstants.VKBlocksPrefix}.Governance";

    /// <summary>
    /// VK1101: Enum member must have explicit integer assignment.
    /// </summary>
    public static readonly DiagnosticDescriptor EnumMemberMustHaveExplicitValue = new(
        id: "VK1101",
        title: "Enum member must have an explicit value assignment",
        messageFormat: "Enum member '{0}' must have an explicit integer value assignment (e.g. '{0} = 0').",
        category: EnumCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "All enum members in VK.Blocks must have explicit numeric values to guarantee deterministic serialization and database backward compatibility.");

    /// <summary>
    /// VK1102: Enum must explicitly declare underlying type.
    /// </summary>
    public static readonly DiagnosticDescriptor EnumMustDeclareUnderlyingType = new(
        id: "VK1102",
        title: "Enum must explicitly declare an underlying type",
        messageFormat: "Enum '{0}' must explicitly declare an underlying type (e.g. 'public enum {0} : byte').",
        category: EnumCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Enums in VK.Blocks must explicitly declare an underlying type (: byte, : short, : int) to ensure deterministic memory and storage footprint.");

    private const string AuthenticationCategory = $"{VKBlocksConstants.VKBlocksPrefix}.Authentication";

    /// <summary>
    /// VK1201: Multiple OAuth provider mappers registered for the same provider key.
    /// </summary>
    public static readonly DiagnosticDescriptor DuplicateOAuthProviderMapper = new(
        id: "VK1201",
        title: "Duplicate OAuth provider mapper",
        messageFormat: "Multiple OAuth mappers found for provider '{0}'. Only '{1}' will be registered.",
        category: AuthenticationCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Each OAuth provider key should map to a single IVKOAuthClaimsMapper implementation within an assembly.");

    private const string PersistCategory = $"{VKBlocksConstants.VKBlocksPrefix}.Persistence";

    /// <summary>
    /// VK2001: Missing AddGeneratedAggregateRepositories() call.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingAggregateRepositoriesRegistration = new(
        id: "VK2001",
        title: "Missing aggregate repository registration",
        messageFormat: "Assembly '{0}' declares [VKPersistEntity] entities but does not call 'services.AddGeneratedAggregateRepositories()' in DI setup.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Assemblies declaring [VKPersistEntity] must register generated strongly-typed aggregate repositories via services.AddGeneratedAggregateRepositories().");

    /// <summary>
    /// VK2002: Missing AddGeneratedModelContributors() call.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingModelContributorsRegistration = new(
        id: "VK2002",
        title: "Missing model and convention contributor registration",
        messageFormat: "Assembly '{0}' declares [VKPersistEntity] entities but does not call 'services.AddGeneratedModelContributors()' in DI setup.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Assemblies declaring [VKPersistEntity] must register model configuration and type conventions via services.AddGeneratedModelContributors().");

    /// <summary>
    /// VK2010: Nesting depth in [VKPersistEntity] exceeds 1-level limit.
    /// </summary>
    public static readonly DiagnosticDescriptor NestingDepthExceedsLimit = new(
        id: "VK2010",
        title: "Nesting depth in [VKPersistEntity] exceeds 1-level limit",
        messageFormat: "Property '{0}' in [VKPersistEntity] exceeds the 1-level nesting limit. Decompose nested models into independent Aggregate Roots per DDD small aggregate principles or implement 'OnMapOntoCustom' for manual handling.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "VKPersistEntity supports at most 1 level of child collection projection or value object flattening to enforce DDD small aggregate boundaries.");

    /// <summary>
    /// VK2011: Child entity in ProjectBy missing parent foreign key.
    /// </summary>
    public static readonly DiagnosticDescriptor ProjectByMissingForeignKey = new(
        id: "VK2011",
        title: "Child entity in ProjectBy missing parent foreign key",
        messageFormat: "Child entity '{0}' in ProjectBy collection '{1}' must declare a foreign key property pointing to parent '{2}'.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Every child entity in a ProjectBy collection must declare a foreign key property matching the parent entity/domain ID.");

    /// <summary>
    /// VK2012: Child entity in ProjectBy missing primary or discriminator key.
    /// </summary>
    public static readonly DiagnosticDescriptor ProjectByMissingKey = new(
        id: "VK2012",
        title: "Child entity in ProjectBy missing primary or discriminator key",
        messageFormat: "Child entity '{0}' in ProjectBy collection '{1}' must declare an 'Id' property or [VKPersistKey] attribute(s) to enable differential synchronization.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Child entities in ProjectBy collections must declare an Id property or [VKPersistKey] attributes to support deterministic Delete/Update/Insert diff synchronization.");

    /// <summary>
    /// VK2013: FlattenBy value object property missing on persistence entity.
    /// </summary>
    public static readonly DiagnosticDescriptor FlattenByPropertyMissingOnEntity = new(
        id: "VK2013",
        title: "FlattenBy value object property missing on persistence entity",
        messageFormat: "Value object property '{0}.{1}' in FlattenBy does not have a matching column on entity '{2}'.",
        category: PersistCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "All properties of a flattened value object in FlattenBy must have corresponding database columns on the persistence entity.");

    private const string AICategory = $"{VKBlocksConstants.VKBlocksPrefix}.AI";

    /// <summary>
    /// VK1301: [VKIntentContract] type must be a sealed partial record implementing IVKIntentContract&lt;TSelf&gt;.
    /// </summary>
    public static readonly DiagnosticDescriptor IntentContractMustBeSealedPartialRecord = new(
        id: "VK1301",
        title: "Invalid [VKIntentContract] target declaration",
        messageFormat: "Type '{0}' decorated with [VKIntentContract] must be a 'sealed partial record' implementing 'IVKIntentContract<{0}>'",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Intent contracts must be sealed partial records implementing IVKIntentContract<TSelf> to support reflection-free plan generation.");

    /// <summary>
    /// VK1302: [VKIntentQuestion] or [VKIntentGenerate] property type does not match declared VKIntentRole.
    /// </summary>
    public static readonly DiagnosticDescriptor IntentRolePropertyTypeMismatch = new(
        id: "VK1302",
        title: "Intent role property type mismatch",
        messageFormat: "Property '{0}' with VKIntentRole.{1} has incompatible type '{2}' (expected '{3}')",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Infrastructure roles (ReplyGate, RecallGate, ToolGate, QueryCue, RoutingProfile) require exact matching property types.");

    /// <summary>
    /// VK1303: [VKIntentGenerate(When = ...)] references a missing or non-boolean property.
    /// </summary>
    public static readonly DiagnosticDescriptor IntentGenerateWhenInvalid = new(
        id: "VK1303",
        title: "Invalid [VKIntentGenerate] When reference",
        messageFormat: "[VKIntentGenerate(When = \"{0}\")] on property '{1}' must reference an existing 'bool' property on '{2}'",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The When property referenced by [VKIntentGenerate] must exist on the same contract record and have type bool.");

    /// <summary>
    /// VK1304: Choice/Score enum property is not an enum or is missing [VKIntentChoice] on one or more members.
    /// </summary>
    public static readonly DiagnosticDescriptor IntentChoiceMissingAttribute = new(
        id: "VK1304",
        title: "Missing [VKIntentChoice] on intent choice enum",
        messageFormat: "Enum '{0}' used by property '{1}' is missing [VKIntentChoice] on member '{2}' (or property is not an enum)",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "All enum members of a Choice or Score intent question must declare [VKIntentChoice(\"...\")].");

    /// <summary>
    /// VK1305: [VKIntentQuestion] MinConfidence must be between 0.0 and 1.0.
    /// </summary>
    public static readonly DiagnosticDescriptor IntentMinConfidenceOutOfRange = new(
        id: "VK1305",
        title: "Intent MinConfidence out of range",
        messageFormat: "[VKIntentQuestion] on property '{0}' has MinConfidence '{1}', which must be between 0.0 and 1.0",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "MinConfidence thresholds must be within the inclusive range [0.0, 1.0].");

    /// <summary>
    /// VK1306: Property cannot have both [VKIntentQuestion] and [VKIntentGenerate].
    /// </summary>
    public static readonly DiagnosticDescriptor IntentPropertyConflictingAttributes = new(
        id: "VK1306",
        title: "Conflicting intent property attributes",
        messageFormat: "Property '{0}' cannot be decorated with both [VKIntentQuestion] and [VKIntentGenerate]",
        category: AICategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each intent contract property must be either a closed-set question or a conditional generator, not both.");
}

