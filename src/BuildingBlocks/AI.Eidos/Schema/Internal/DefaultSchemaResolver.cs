using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Schema.Internal;

internal sealed class DefaultSchemaResolver(
    IVKSchemaFactory schemaFactory,
    IOptions<VKSchemaOptions>? options = null) : IVKSchemaResolver
{
    private readonly ConcurrentDictionary<string, VKAIEidosResponseContract> _versionedRegistry = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _versionedOrder = new();
    private readonly ConcurrentDictionary<string, VKAIEidosResponseContract> _defaultRegistry = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _defaultOrder = new();
    private readonly IVKSchemaFactory _schemaFactory = VKGuard.NotNull(schemaFactory);
    private readonly VKSchemaOptions _options = options?.Value ?? new VKSchemaOptions();

    public void RegisterContract(VKAIEidosResponseContract contract)
    {
        VKGuard.NotNull(contract);

        var versionedKey = BuildVersionedKey(contract.ContractName, contract.Version);
        SetBounded(_versionedRegistry, _versionedOrder, versionedKey, contract);

        // Register latest as default version for contract when no specific version is requested.
        SetBounded(_defaultRegistry, _defaultOrder, contract.ContractName, contract);
    }

    public Task<VKResult<VKAIEidosResponseContract>> ResolveForContextAsync(
        string contractName,
        string? version = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(contractName);

        if (!string.IsNullOrWhiteSpace(version) &&
            _versionedRegistry.TryGetValue(BuildVersionedKey(contractName, version), out var versionedContract))
        {
            return Task.FromResult(VKResult.Success(versionedContract));
        }

        if (_defaultRegistry.TryGetValue(contractName, out var defaultContract))
        {
            return Task.FromResult(VKResult.Success(defaultContract));
        }

        return Task.FromResult(VKResult.Failure<VKAIEidosResponseContract>(
            VKAIEidosErrors.Schema.ContractNotFound(contractName)));
    }

    public async Task<VKAIEidosResponseContract?> ResolveFromArgsAsync(
        VKAIEidosRequestArgs? args,
        CancellationToken cancellationToken = default)
    {
        if (args?.ContractSpec is null)
        {
            return null;
        }

        switch (args.ContractSpec)
        {
            case VKExplicitContractSpec explicitSpec:
                return explicitSpec.Contract;

            case VKNamedContractSpec namedSpec:
                var contractRes = await ResolveForContextAsync(namedSpec.ContractName, namedSpec.Version, cancellationToken).ConfigureAwait(false);
                return contractRes.IsSuccess ? contractRes.Value : null;

            case VKTypeContractSpec typeSpec:
                return _schemaFactory.CreateContract(typeSpec.TargetType, typeSpec.ContractName ?? typeSpec.TargetType.Name, version: typeSpec.Version);

            default:
                return null;
        }
    }

    private void SetBounded(
        ConcurrentDictionary<string, VKAIEidosResponseContract> registry,
        ConcurrentQueue<string> order,
        string key,
        VKAIEidosResponseContract contract)
    {
        var maxEntries = Math.Max(1, _options.MaxRegisteredContracts);
        if (registry.TryAdd(key, contract))
        {
            order.Enqueue(key);
            while (registry.Count > maxEntries && order.TryDequeue(out var oldestKey))
            {
                if (!string.Equals(oldestKey, key, StringComparison.Ordinal))
                {
                    registry.TryRemove(oldestKey, out _);
                }
            }
        }
        else
        {
            registry[key] = contract;
        }
    }

    private static string BuildVersionedKey(string contractName, string version)
        => $"{contractName}:{version}";
}
