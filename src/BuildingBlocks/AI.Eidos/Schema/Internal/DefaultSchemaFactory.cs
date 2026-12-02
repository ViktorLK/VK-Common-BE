using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Schema.Internal;

/// <summary>
/// Default implementation of <see cref="IVKSchemaFactory"/> with bounded caching and JSON Schema header injection.
/// </summary>
internal sealed class DefaultSchemaFactory : IVKSchemaFactory
{
    private const int MaxDepth = 32;

    private static readonly JsonSchemaExporterOptions DefaultExporterOptions = new()
    {
        TransformSchemaNode = (context, schema) =>
        {
            if (schema is not JsonObject obj)
            {
                return schema;
            }

            if (context.PropertyInfo is { } propInfo)
            {
                var descAttr = propInfo.AttributeProvider?
                    .GetCustomAttributes(typeof(DescriptionAttribute), inherit: true)
                    .OfType<DescriptionAttribute>()
                    .FirstOrDefault();

                if (descAttr is not null && !string.IsNullOrWhiteSpace(descAttr.Description) && !obj.ContainsKey("description"))
                {
                    obj["description"] = descAttr.Description;
                }
            }
            else if (context.TypeInfo is { } typeInfo && !obj.ContainsKey("description"))
            {
                var typeDescAttr = typeInfo.Type.GetCustomAttribute<DescriptionAttribute>(inherit: true);
                if (typeDescAttr is not null && !string.IsNullOrWhiteSpace(typeDescAttr.Description))
                {
                    obj["description"] = typeDescAttr.Description;
                }
            }

            return schema;
        }
    };

    private readonly BoundedCache<string, VKAIEidosSchema> _schemaCache;
    private readonly VKSchemaOptions _options;

    public DefaultSchemaFactory(IOptions<VKSchemaOptions> options)
    {
        _options = VKGuard.NotNull(options).Value;
        _schemaCache = new BoundedCache<string, VKAIEidosSchema>(_options.MaxCachedSchemas, StringComparer.Ordinal);
    }

    public VKAIEidosSchema FromType<T>(
        string? schemaName = null,
        JsonSerializerOptions? serializerOptions = null,
        IReadOnlyDictionary<string, string>? templateArgs = null)
    {
        return FromType(typeof(T), schemaName, serializerOptions, templateArgs);
    }

    public VKAIEidosSchema FromType(
        Type targetType,
        string? schemaName = null,
        JsonSerializerOptions? serializerOptions = null,
        IReadOnlyDictionary<string, string>? templateArgs = null)
    {
        VKGuard.NotNull(targetType);

        var name = schemaName ?? targetType.Name;
        var cacheKey = BuildCacheKey("type", targetType, name, serializerOptions, templateArgs);

        if (_options.EnableSchemaCache && _schemaCache.TryGetValue(cacheKey, out var cachedSchema))
        {
            return cachedSchema;
        }

        var options = serializerOptions ?? JsonSerializerOptions.Default;
        var node = options.GetJsonSchemaAsNode(targetType, DefaultExporterOptions);

        if (node is JsonObject objNode && _options.InjectSchemaHeader)
        {
            InjectSchemaHeaders(objNode, name);
        }

        var requiredList = ExtractRequiredProperties(targetType, node, options);

        if (node is JsonObject rootObj && templateArgs is { Count: > 0 })
        {
            ApplyTemplateReplacements(rootObj, templateArgs);
        }

        var rawJson = node.ToJsonString();
        var fingerprint = ComputeFingerprint(node);

        var result = new VKAIEidosSchema
        {
            SchemaName = name,
            RawJsonSchema = rawJson,
            RequiredProperties = requiredList,
            Fingerprint = fingerprint
        };

        if (_options.EnableSchemaCache)
        {
            _schemaCache.Set(cacheKey, result);
        }

        return result;
    }

    public VKAIEidosResponseContract CreateContract<T>(
        string contractName,
        string? description = null,
        string? schemaName = null,
        string? version = null,
        JsonSerializerOptions? serializerOptions = null,
        IReadOnlyDictionary<string, string>? templateArgs = null)
    {
        return CreateContract(typeof(T), contractName, description, schemaName, version, serializerOptions, templateArgs);
    }

    public VKAIEidosResponseContract CreateContract(
        Type targetType,
        string contractName,
        string? description = null,
        string? schemaName = null,
        string? version = null,
        JsonSerializerOptions? serializerOptions = null,
        IReadOnlyDictionary<string, string>? templateArgs = null)
    {
        VKGuard.NotNull(targetType);
        VKGuard.NotNullOrWhiteSpace(contractName);

        var schema = FromType(targetType, schemaName, serializerOptions, templateArgs);
        var resolvedVersion = string.IsNullOrWhiteSpace(version) ? "1.0" : version;
        var typeIdentifier = targetType.FullName ?? targetType.Name;

        return new VKAIEidosResponseContract
        {
            ContractId = $"{contractName}:{typeIdentifier}:{resolvedVersion}",
            ContractName = contractName,
            Description = description ?? $"Response contract generated for {targetType.Name}",
            Version = resolvedVersion,
            Schema = schema
        };
    }

    public VKAIEidosSchema FromPolymorphicType<TBase>(
        string? schemaName = null,
        string discriminatorProperty = "type",
        JsonSerializerOptions? serializerOptions = null)
    {
        return FromPolymorphicType(typeof(TBase), schemaName, discriminatorProperty, serializerOptions);
    }

    public VKAIEidosSchema FromPolymorphicType(
        Type baseType,
        string? schemaName = null,
        string discriminatorProperty = "type",
        JsonSerializerOptions? serializerOptions = null)
    {
        VKGuard.NotNull(baseType);
        VKGuard.NotNullOrWhiteSpace(discriminatorProperty);

        var name = schemaName ?? baseType.Name;
        var cacheKey = BuildCacheKey($"poly:{discriminatorProperty}", baseType, name, serializerOptions, templateArgs: null);
        if (_options.EnableSchemaCache && _schemaCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var derivedAttributes = baseType.GetCustomAttributes<JsonDerivedTypeAttribute>().ToList();
        if (derivedAttributes.Count == 0)
        {
            return FromType(baseType, name, serializerOptions);
        }

        var oneOfArray = new JsonArray();
        foreach (var attr in derivedAttributes)
        {
            var derivedType = attr.DerivedType;
            var typeDiscriminatorValue = attr.TypeDiscriminator?.ToString() ?? derivedType.Name;

            var branchSchema = FromType(derivedType, derivedType.Name, serializerOptions);
            var branchDoc = JsonNode.Parse(branchSchema.RawJsonSchema);

            if (branchDoc is JsonObject branchObj)
            {
                // Keep $schema / $id only at the root polymorphic document.
                branchObj.Remove("$schema");
                branchObj.Remove("$id");

                if (branchObj["properties"] is not JsonObject props)
                {
                    props = [];
                    branchObj["properties"] = props;
                }

                props[discriminatorProperty] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray { typeDiscriminatorValue }
                };

                if (branchObj["required"] is not JsonArray reqArr)
                {
                    reqArr = [];
                    branchObj["required"] = reqArr;
                }

                if (!reqArr.Any(x => x is JsonValue jv && jv.TryGetValue<string>(out var s) && s == discriminatorProperty))
                {
                    reqArr.Add(discriminatorProperty);
                }

                oneOfArray.Add(branchObj);
            }
        }

        var rootNode = new JsonObject
        {
            ["type"] = "object",
            ["discriminator"] = new JsonObject
            {
                ["propertyName"] = discriminatorProperty
            },
            ["oneOf"] = oneOfArray
        };

        if (_options.InjectSchemaHeader)
        {
            InjectSchemaHeaders(rootNode, name);
        }

        var rawJson = rootNode.ToJsonString();
        var fingerprint = ComputeFingerprint(rootNode);

        var result = new VKAIEidosSchema
        {
            SchemaName = name,
            RawJsonSchema = rawJson,
            RequiredProperties = [discriminatorProperty],
            Fingerprint = fingerprint
        };

        if (_options.EnableSchemaCache)
        {
            _schemaCache.Set(cacheKey, result);
        }

        return result;
    }

    public string MergeSchemas(string baseSchemaJson, string overlaySchemaJson)
    {
        return SchemaComposer.MergeSchemas(baseSchemaJson, overlaySchemaJson);
    }

    public VKAIEidosSchema Compose(
        VKAIEidosSchema baseSchema,
        params VKSchemaFragment[] fragments)
    {
        return SchemaComposer.Compose(baseSchema, fragments);
    }

    public string ComputeFingerprint(string rawJsonSchema)
    {
        return SchemaFingerprint.Compute(rawJsonSchema);
    }

    public string ComputeFingerprint(JsonNode node)
    {
        return SchemaFingerprint.Compute(node);
    }

    private void InjectSchemaHeaders(JsonObject objNode, string schemaName)
    {
        if (!objNode.ContainsKey("$schema"))
        {
            objNode["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        }

        if (!objNode.ContainsKey("$id"))
        {
            var baseUri = _options.SchemaIdBaseUri?.TrimEnd('/') ?? "https://vkblocks.io/schemas";
            objNode["$id"] = $"{baseUri}/{schemaName}.json";
        }
    }

    private static string BuildCacheKey(
        string prefix,
        Type targetType,
        string schemaName,
        JsonSerializerOptions? serializerOptions,
        IReadOnlyDictionary<string, string>? templateArgs)
    {
        var sb = new StringBuilder(128);
        sb.Append(prefix)
            .Append('|')
            .Append(targetType.AssemblyQualifiedName ?? targetType.FullName ?? targetType.Name)
            .Append('|')
            .Append(schemaName)
            .Append('|');

        if (serializerOptions is null)
        {
            sb.Append("default");
        }
        else
        {
            sb.Append(serializerOptions.PropertyNamingPolicy?.GetType().FullName ?? "none")
                .Append(',')
                .Append(serializerOptions.DictionaryKeyPolicy?.GetType().FullName ?? "none")
                .Append(',')
                .Append(serializerOptions.PropertyNameCaseInsensitive ? '1' : '0')
                .Append(',')
                .Append(serializerOptions.IncludeFields ? '1' : '0')
                .Append(',')
                .Append((int)serializerOptions.DefaultIgnoreCondition)
                .Append(',')
                .Append((int)serializerOptions.NumberHandling)
                .Append(',');

            for (int i = 0; i < serializerOptions.Converters.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(serializerOptions.Converters[i].GetType().FullName);
            }
        }

        if (templateArgs is { Count: > 0 })
        {
            sb.Append('|');
            foreach (var (k, v) in templateArgs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                sb.Append(k).Append('=').Append(v).Append(';');
            }
        }

        return sb.ToString();
    }

    private static void ApplyTemplateReplacements(
        JsonNode node,
        IReadOnlyDictionary<string, string> templateArgs,
        int depth = 0)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        if (node is JsonObject obj)
        {
            if (obj.TryGetPropertyValue("description", out var descNode) &&
                descNode is JsonValue val &&
                val.TryGetValue<string>(out var descStr))
            {
                foreach (var (key, value) in templateArgs)
                {
                    descStr = descStr.Replace($"{{{key}}}", value, StringComparison.OrdinalIgnoreCase);
                }
                obj["description"] = descStr;
            }

            foreach (var (_, child) in obj)
            {
                if (child is not null)
                {
                    ApplyTemplateReplacements(child, templateArgs, depth + 1);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is not null)
                {
                    ApplyTemplateReplacements(item, templateArgs, depth + 1);
                }
            }
        }
    }

    private static List<string> ExtractRequiredProperties(Type targetType, JsonNode? node, JsonSerializerOptions serializerOptions)
    {
        if (node is not JsonObject obj)
        {
            return [];
        }

        // Local instance prevents cross-thread shared mutable NullabilityInfoContext state (EID-08).
        var nullabilityContext = new NullabilityInfoContext();
        var visited = new HashSet<Type>();
        return PopulateRequiredPropertiesRecursive(targetType, obj, serializerOptions, nullabilityContext, visited, depth: 0);
    }

    private static List<string> PopulateRequiredPropertiesRecursive(
        Type targetType,
        JsonObject obj,
        JsonSerializerOptions serializerOptions,
        NullabilityInfoContext nullabilityContext,
        HashSet<Type> visited,
        int depth)
    {
        if (depth > MaxDepth || !visited.Add(targetType))
        {
            return ReadRequiredArray(obj);
        }

        try
        {
            if (!obj.ContainsKey("required") || obj["required"] is not JsonArray requiredArray)
            {
                requiredArray = [];
                obj["required"] = requiredArray;
            }

            var propertiesMap = targetType.GetProperties(BindingFlags.Public | BindingFlags.Instance);
            var jsonPropNames = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in propertiesMap)
            {
                var jsonPropAttr = p.GetCustomAttribute<JsonPropertyNameAttribute>();
                var propName = jsonPropAttr?.Name
                    ?? serializerOptions.PropertyNamingPolicy?.ConvertName(p.Name)
                    ?? p.Name;
                jsonPropNames[propName] = p;
            }

            if (obj.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject propertiesObj)
            {
                foreach (var (jsonPropName, propNode) in propertiesObj)
                {
                    bool isRequired;
                    if (jsonPropNames.TryGetValue(jsonPropName, out var pInfo))
                    {
                        if (propNode is JsonObject propObj && !propObj.ContainsKey("description"))
                        {
                            var descAttr = pInfo.GetCustomAttribute<DescriptionAttribute>();
                            if (descAttr is not null && !string.IsNullOrWhiteSpace(descAttr.Description))
                            {
                                propObj["description"] = descAttr.Description;
                            }
                        }

                        var hasRequiredAttr = pInfo.GetCustomAttribute<JsonRequiredAttribute>() is not null ||
                                             pInfo.GetCustomAttribute<RequiredAttribute>() is not null;

                        var isNullableType = Nullable.GetUnderlyingType(pInfo.PropertyType) is not null ||
                                             nullabilityContext.Create(pInfo).WriteState == NullabilityState.Nullable;

                        isRequired = hasRequiredAttr || !isNullableType;

                        if (propNode is JsonObject nestedObj && !nestedObj.ContainsKey("$ref"))
                        {
                            var unwrappedType = Nullable.GetUnderlyingType(pInfo.PropertyType) ?? pInfo.PropertyType;
                            if (nestedObj.ContainsKey("properties"))
                            {
                                PopulateRequiredPropertiesRecursive(unwrappedType, nestedObj, serializerOptions, nullabilityContext, visited, depth + 1);
                            }
                            else if (nestedObj.TryGetPropertyValue("items", out var itemsNode) &&
                                     itemsNode is JsonObject itemsObj &&
                                     itemsObj.ContainsKey("properties") &&
                                     TryGetSequenceElementType(unwrappedType, out var elemType))
                            {
                                PopulateRequiredPropertiesRecursive(elemType, itemsObj, serializerOptions, nullabilityContext, visited, depth + 1);
                            }
                        }
                    }
                    else
                    {
                        isRequired = true;
                    }

                    if (isRequired && !requiredArray.Any(x => x is JsonValue jv && jv.TryGetValue<string>(out var s) && s == jsonPropName))
                    {
                        requiredArray.Add(jsonPropName);
                    }
                }
            }

            return ReadRequiredArray(obj);
        }
        finally
        {
            visited.Remove(targetType);
        }
    }

    private static bool TryGetSequenceElementType(Type type, out Type elementType)
    {
        if (type.IsArray && type.GetElementType() is { } arrayElem)
        {
            elementType = arrayElem;
            return true;
        }

        if (type.IsGenericType)
        {
            var genArgs = type.GetGenericArguments();
            if (genArgs.Length == 1)
            {
                elementType = genArgs[0];
                return true;
            }
        }

        elementType = typeof(object);
        return false;
    }

    private static List<string> ReadRequiredArray(JsonObject obj)
    {
        if (obj["required"] is not JsonArray requiredArray)
        {
            return [];
        }

        var requiredList = new List<string>(requiredArray.Count);
        foreach (var item in requiredArray)
        {
            if (item is JsonValue jv && jv.TryGetValue<string>(out var reqName))
            {
                requiredList.Add(reqName);
            }
        }

        return requiredList;
    }
}
