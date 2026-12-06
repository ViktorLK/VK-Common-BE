using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Materialization.Internal;

internal sealed class DefaultMaterializationValidator : IVKMaterializationValidator // [AP.01]
{
    private const int MaxValidationDepth = 32;

    public VKResult<VKMaterializationValidationResult> Validate(string rawJson, VKAIEidosSchema schema)
    {
        VKGuard.NotNullOrWhiteSpace(rawJson);
        VKGuard.NotNull(schema);

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var structuredErrors = new List<VKMaterializationValidationError>();

            if (!string.IsNullOrWhiteSpace(schema.RawJsonSchema))
            {
                try
                {
                    using var schemaDoc = JsonDocument.Parse(schema.RawJsonSchema);
                    var schemaRoot = ResolveSchemaNode(schemaDoc.RootElement, schemaDoc.RootElement);

                    if (root.ValueKind == JsonValueKind.Array && IsArrayRootSchema(schemaRoot))
                    {
                        ValidateElementAgainstSchema(root, schemaRoot, schemaDoc.RootElement, structuredErrors, "$", 0);
                    }
                    else if (root.ValueKind != JsonValueKind.Object)
                    {
                        structuredErrors.Add(new VKMaterializationValidationError
                        {
                            Category = VKMaterializationErrorCategory.TypeMismatch,
                            PropertyPath = "$",
                            Expected = IsArrayRootSchema(schemaRoot) ? "array" : "object",
                            Actual = root.ValueKind.ToString(),
                            Message = $"Root element kind '{root.ValueKind}' does not match expected root schema."
                        });
                    }
                    else
                    {
                        ValidateRootRequiredProperties(root, schema.RequiredProperties, structuredErrors);

                        if (schemaRoot.TryGetProperty("oneOf", out var oneOfElem) && oneOfElem.ValueKind == JsonValueKind.Array)
                        {
                            ValidateUnion(root, schemaDoc.RootElement, schemaRoot, oneOfElem, structuredErrors);
                        }
                        else
                        {
                            ValidateObjectProperties(root, schemaRoot, schemaDoc.RootElement, structuredErrors, string.Empty, 0);
                        }
                    }
                }
                catch (JsonException ex)
                {
                    return VKResult.Failure<VKMaterializationValidationResult>(VKAIEidosErrors.Schema.MalformedJsonSchema(ex.Message));
                }
            }
            else
            {
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return VKResult.Success(VKMaterializationValidationResult.Failure(
                    [
                        new VKMaterializationValidationError
                        {
                            Category = VKMaterializationErrorCategory.TypeMismatch,
                            PropertyPath = "$",
                            Expected = "object",
                            Actual = root.ValueKind.ToString(),
                            Message = "Root element is not a JSON object."
                        }
                    ]));
                }

                ValidateRootRequiredProperties(root, schema.RequiredProperties, structuredErrors);
            }

            if (structuredErrors.Count > 0)
            {
                return VKResult.Success(VKMaterializationValidationResult.Failure(structuredErrors));
            }

            return VKResult.Success(VKMaterializationValidationResult.Success());
        }
        catch (JsonException ex)
        {
            return VKResult.Success(VKMaterializationValidationResult.Failure(
            [
                new VKMaterializationValidationError
                {
                    Category = VKMaterializationErrorCategory.Syntax,
                    PropertyPath = "$",
                    Actual = ex.Message,
                    Message = $"Invalid JSON syntax: {ex.Message}"
                }
            ]));
        }
    }

    private static void ValidateRootRequiredProperties(
        JsonElement root,
        IReadOnlyList<string> requiredProperties,
        List<VKMaterializationValidationError> structuredErrors)
    {
        foreach (var prop in requiredProperties)
        {
            if (!root.TryGetProperty(prop, out _))
            {
                structuredErrors.Add(new VKMaterializationValidationError
                {
                    Category = VKMaterializationErrorCategory.MissingRequired,
                    PropertyPath = prop,
                    Message = $"Missing required property '{prop}'."
                });
            }
        }
    }

    private static bool IsArrayRootSchema(JsonElement schemaRoot)
    {
        if (schemaRoot.ValueKind != JsonValueKind.Object || !schemaRoot.TryGetProperty("type", out var typeProp))
        {
            return false;
        }

        if (typeProp.ValueKind == JsonValueKind.String)
        {
            return string.Equals(typeProp.GetString(), "array", StringComparison.Ordinal);
        }

        if (typeProp.ValueKind == JsonValueKind.Array)
        {
            return typeProp.EnumerateArray().Any(t =>
                t.ValueKind == JsonValueKind.String &&
                string.Equals(t.GetString(), "array", StringComparison.Ordinal));
        }

        return false;
    }

    private static void ValidateUnion(
        JsonElement root,
        JsonElement documentRoot,
        JsonElement schemaRoot,
        JsonElement oneOfElem,
        List<VKMaterializationValidationError> structuredErrors)
    {
        string discPropName = "type";
        if (schemaRoot.TryGetProperty("discriminator", out var discElem) &&
            discElem.TryGetProperty("propertyName", out var propNameElem) &&
            propNameElem.ValueKind == JsonValueKind.String)
        {
            discPropName = propNameElem.GetString() ?? "type";
        }

        if (!root.TryGetProperty(discPropName, out var discValElem))
        {
            structuredErrors.Add(new VKMaterializationValidationError
            {
                Category = VKMaterializationErrorCategory.MissingRequired,
                PropertyPath = discPropName,
                Message = $"Missing discriminator property '{discPropName}' required for union contract."
            });
            return;
        }

        if (discValElem.ValueKind != JsonValueKind.String)
        {
            structuredErrors.Add(new VKMaterializationValidationError
            {
                Category = VKMaterializationErrorCategory.TypeMismatch,
                PropertyPath = discPropName,
                Expected = "string",
                Actual = discValElem.ValueKind.ToString(),
                Message = $"Discriminator property '{discPropName}' kind '{discValElem.ValueKind}' must be 'string'."
            });
            return;
        }

        var discVal = discValElem.GetString();
        JsonElement? matchingBranch = null;

        foreach (var rawBranch in oneOfElem.EnumerateArray())
        {
            var branch = ResolveSchemaNode(rawBranch, documentRoot);
            if (branch.TryGetProperty("properties", out var branchProps) &&
                branchProps.TryGetProperty(discPropName, out var branchDiscProp) &&
                branchDiscProp.TryGetProperty("enum", out var enumArr) &&
                enumArr.ValueKind == JsonValueKind.Array)
            {
                if (enumArr.EnumerateArray().Any(e =>
                        e.ValueKind == JsonValueKind.String &&
                        string.Equals(e.GetString(), discVal, StringComparison.OrdinalIgnoreCase)))
                {
                    matchingBranch = branch;
                    break;
                }
            }
        }

        if (matchingBranch is null)
        {
            structuredErrors.Add(new VKMaterializationValidationError
            {
                Category = VKMaterializationErrorCategory.ConstraintViolation,
                PropertyPath = discPropName,
                Actual = discVal,
                Message = $"Unknown discriminator value '{discVal}' for union contract."
            });
            return;
        }

        ValidateObjectProperties(root, matchingBranch.Value, documentRoot, structuredErrors, string.Empty, 0);
    }

    private static void ValidateObjectProperties(
        JsonElement root,
        JsonElement rawTargetSchemaNode,
        JsonElement documentRoot,
        List<VKMaterializationValidationError> structuredErrors,
        string currentPath = "",
        int depth = 0)
    {
        if (depth > MaxValidationDepth)
        {
            return;
        }

        var targetSchemaNode = ResolveSchemaNode(rawTargetSchemaNode, documentRoot);
        if (targetSchemaNode.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        bool strictNoAdditional = targetSchemaNode.TryGetProperty("additionalProperties", out var addPropElem) &&
                                  addPropElem.ValueKind == JsonValueKind.False;

        if (targetSchemaNode.TryGetProperty("required", out var branchRequired) && branchRequired.ValueKind == JsonValueKind.Array)
        {
            foreach (var reqItem in branchRequired.EnumerateArray())
            {
                var reqPropName = reqItem.ValueKind == JsonValueKind.String ? reqItem.GetString() : null;
                if (reqPropName is not null && !root.TryGetProperty(reqPropName, out _))
                {
                    var fullReqPath = string.IsNullOrEmpty(currentPath) ? reqPropName : $"{currentPath}.{reqPropName}";
                    if (!structuredErrors.Any(e => e.PropertyPath == fullReqPath && e.Category == VKMaterializationErrorCategory.MissingRequired))
                    {
                        structuredErrors.Add(new VKMaterializationValidationError
                        {
                            Category = VKMaterializationErrorCategory.MissingRequired,
                            PropertyPath = fullReqPath,
                            Message = $"Missing required property '{fullReqPath}'."
                        });
                    }
                }
            }
        }

        if (targetSchemaNode.TryGetProperty("properties", out var propertiesElement) &&
            propertiesElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in root.EnumerateObject())
            {
                var fullPropPath = string.IsNullOrEmpty(currentPath) ? prop.Name : $"{currentPath}.{prop.Name}";

                if (propertiesElement.TryGetProperty(prop.Name, out var rawSchemaPropDef))
                {
                    var schemaPropDef = ResolveSchemaNode(rawSchemaPropDef, documentRoot);

                    bool isPropRequired = targetSchemaNode.TryGetProperty("required", out var reqArray) &&
                                          reqArray.ValueKind == JsonValueKind.Array &&
                                          reqArray.EnumerateArray().Any(r => r.ValueKind == JsonValueKind.String && r.GetString() == prop.Name);

                    if (prop.Value.ValueKind == JsonValueKind.Null)
                    {
                        bool isNullable = !isPropRequired || IsSchemaNodeNullable(schemaPropDef);
                        if (!isNullable)
                        {
                            structuredErrors.Add(new VKMaterializationValidationError
                            {
                                Category = VKMaterializationErrorCategory.TypeMismatch,
                                PropertyPath = fullPropPath,
                                Expected = "non-null",
                                Actual = "Null",
                                Message = $"Property '{fullPropPath}' cannot be null."
                            });
                        }
                        continue;
                    }

                    ValidateTypeConstraint(prop.Value, schemaPropDef, fullPropPath, "Property", structuredErrors);
                    ValidateEnumConstraint(prop.Value, schemaPropDef, fullPropPath, structuredErrors);

                    if (prop.Value.ValueKind == JsonValueKind.Object && schemaPropDef.ValueKind == JsonValueKind.Object)
                    {
                        ValidateObjectProperties(prop.Value, schemaPropDef, documentRoot, structuredErrors, fullPropPath, depth + 1);
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.Array &&
                             schemaPropDef.TryGetProperty("items", out var rawItemsSchema))
                    {
                        var itemsSchema = ResolveSchemaNode(rawItemsSchema, documentRoot);
                        if (itemsSchema.ValueKind == JsonValueKind.Object)
                        {
                            var itemIdx = 0;
                            foreach (var itemElement in prop.Value.EnumerateArray())
                            {
                                var itemPath = $"{fullPropPath}[{itemIdx}]";
                                ValidateElementAgainstSchema(itemElement, itemsSchema, documentRoot, structuredErrors, itemPath, depth + 1);
                                itemIdx++;
                            }
                        }
                    }
                }
                else if (strictNoAdditional)
                {
                    structuredErrors.Add(new VKMaterializationValidationError
                    {
                        Category = VKMaterializationErrorCategory.ExtraneousFields,
                        PropertyPath = fullPropPath,
                        Message = $"Extraneous property '{fullPropPath}' is not allowed by contract schema."
                    });
                }
            }
        }
    }

    private static void ValidateElementAgainstSchema(
        JsonElement element,
        JsonElement rawSchemaNode,
        JsonElement documentRoot,
        List<VKMaterializationValidationError> structuredErrors,
        string currentPath,
        int depth)
    {
        if (depth > MaxValidationDepth)
        {
            return;
        }

        var schemaNode = ResolveSchemaNode(rawSchemaNode, documentRoot);
        if (schemaNode.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            if (!IsSchemaNodeNullable(schemaNode))
            {
                structuredErrors.Add(new VKMaterializationValidationError
                {
                    Category = VKMaterializationErrorCategory.TypeMismatch,
                    PropertyPath = currentPath,
                    Expected = "non-null",
                    Actual = "Null",
                    Message = $"Item at '{currentPath}' cannot be null."
                });
            }
            return;
        }

        ValidateTypeConstraint(element, schemaNode, currentPath, "Item", structuredErrors);
        ValidateEnumConstraint(element, schemaNode, currentPath, structuredErrors);

        if (element.ValueKind == JsonValueKind.Object)
        {
            ValidateObjectProperties(element, schemaNode, documentRoot, structuredErrors, currentPath, depth + 1);
        }
        else if (element.ValueKind == JsonValueKind.Array &&
                 schemaNode.TryGetProperty("items", out var rawNestedItemsSchema))
        {
            var nestedItemsSchema = ResolveSchemaNode(rawNestedItemsSchema, documentRoot);
            if (nestedItemsSchema.ValueKind == JsonValueKind.Object)
            {
                var itemIdx = 0;
                foreach (var childElement in element.EnumerateArray())
                {
                    var itemPath = $"{currentPath}[{itemIdx}]";
                    ValidateElementAgainstSchema(childElement, nestedItemsSchema, documentRoot, structuredErrors, itemPath, depth + 1);
                    itemIdx++;
                }
            }
        }
    }

    private static void ValidateTypeConstraint(
        JsonElement element,
        JsonElement schemaNode,
        string path,
        string targetLabel,
        List<VKMaterializationValidationError> structuredErrors)
    {
        if (!schemaNode.TryGetProperty("type", out var expectedTypeElem))
        {
            return;
        }

        if (expectedTypeElem.ValueKind == JsonValueKind.String)
        {
            var expectedType = expectedTypeElem.GetString();
            if (!IsTypeMatch(element, expectedType))
            {
                structuredErrors.Add(new VKMaterializationValidationError
                {
                    Category = VKMaterializationErrorCategory.TypeMismatch,
                    PropertyPath = path,
                    Expected = expectedType,
                    Actual = element.ValueKind.ToString(),
                    Message = $"{targetLabel} '{path}' kind '{element.ValueKind}' does not match expected JSON type '{expectedType}'."
                });
            }
        }
        else if (expectedTypeElem.ValueKind == JsonValueKind.Array)
        {
            var allowedTypes = expectedTypeElem.EnumerateArray()
                .Where(t => t.ValueKind == JsonValueKind.String)
                .Select(t => t.GetString())
                .OfType<string>()
                .ToList();

            if (!allowedTypes.Any(t => IsTypeMatch(element, t)))
            {
                structuredErrors.Add(new VKMaterializationValidationError
                {
                    Category = VKMaterializationErrorCategory.TypeMismatch,
                    PropertyPath = path,
                    Expected = string.Join(" | ", allowedTypes),
                    Actual = element.ValueKind.ToString(),
                    Message = $"{targetLabel} '{path}' kind '{element.ValueKind}' does not match any allowed JSON type in [{string.Join(", ", allowedTypes)}]."
                });
            }
        }
    }

    private static void ValidateEnumConstraint(
        JsonElement element,
        JsonElement schemaNode,
        string path,
        List<VKMaterializationValidationError> structuredErrors)
    {
        if (!schemaNode.TryGetProperty("enum", out var enumElement) || enumElement.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var actualValue = element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : element.GetRawText();

        var allowedEnums = enumElement.EnumerateArray()
            .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText())
            .OfType<string>()
            .ToList();

        if (actualValue is null || !allowedEnums.Contains(actualValue, StringComparer.Ordinal))
        {
            structuredErrors.Add(new VKMaterializationValidationError
            {
                Category = VKMaterializationErrorCategory.ConstraintViolation,
                PropertyPath = path,
                Expected = string.Join(", ", allowedEnums),
                Actual = actualValue ?? "null",
                Message = $"Property '{path}' value '{actualValue ?? "null"}' is not in allowed enum values: [{string.Join(", ", allowedEnums)}]."
            });
        }
    }

    private static bool IsSchemaNodeNullable(JsonElement schemaNode)
    {
        if (schemaNode.TryGetProperty("nullable", out var nullElem) && nullElem.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        if (schemaNode.TryGetProperty("type", out var typeElem))
        {
            if (typeElem.ValueKind == JsonValueKind.String &&
                string.Equals(typeElem.GetString(), "null", StringComparison.Ordinal))
            {
                return true;
            }

            if (typeElem.ValueKind == JsonValueKind.Array &&
                typeElem.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && t.GetString() == "null"))
            {
                return true;
            }
        }

        return false;
    }

    private static JsonElement ResolveSchemaNode(JsonElement node, JsonElement documentRoot, int refDepth = 0)
    {
        if (refDepth > 8 || node.ValueKind != JsonValueKind.Object)
        {
            return node;
        }

        if (node.TryGetProperty("$ref", out var refElem) &&
            refElem.ValueKind == JsonValueKind.String &&
            TryResolveJsonPointer(documentRoot, refElem.GetString(), out var resolved))
        {
            return ResolveSchemaNode(resolved, documentRoot, refDepth + 1);
        }

        return node;
    }

    private static bool TryResolveJsonPointer(JsonElement documentRoot, string? pointer, out JsonElement target)
    {
        target = default;
        if (string.IsNullOrWhiteSpace(pointer) || !pointer.StartsWith("#/", StringComparison.Ordinal))
        {
            return false;
        }

        var current = documentRoot;
        var segments = pointer[2..].Split('/');
        foreach (var rawSegment in segments)
        {
            var segment = rawSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out var next))
            {
                return false;
            }

            current = next;
        }

        target = current;
        return true;
    }

    private static bool IsTypeMatch(JsonElement element, string? expectedType)
    {
        var kind = element.ValueKind;
        return expectedType switch
        {
            "string" => kind == JsonValueKind.String,
            "number" => kind == JsonValueKind.Number,
            "integer" => kind == JsonValueKind.Number &&
                         (element.TryGetInt64(out _) ||
                          (element.TryGetDecimal(out var d) && d == decimal.Truncate(d))),
            "boolean" => kind == JsonValueKind.True || kind == JsonValueKind.False,
            "array" => kind == JsonValueKind.Array,
            "object" => kind == JsonValueKind.Object,
            "null" => kind == JsonValueKind.Null,
            _ => true
        };
    }
}
