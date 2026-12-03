using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Schema.Internal;

internal sealed class DefaultSchemaResolver(
    IVKSchemaFactory schemaFactory,
    IOptions<VKSchemaOptions> options) : IVKSchemaResolver
{
    private readonly IVKSchemaFactory _schemaFactory = VKGuard.NotNull(schemaFactory);
    private readonly VKSchemaOptions _options = VKGuard.NotNull(options).Value;
    private readonly BoundedCache<string, VKAIEidosResponseContract> _versionedRegistry =
        new(VKGuard.NotNull(options).Value.MaxRegisteredContracts, StringComparer.Ordinal);
    private readonly BoundedCache<string, VKAIEidosResponseContract> _defaultRegistry =
        new(VKGuard.NotNull(options).Value.MaxRegisteredContracts, StringComparer.Ordinal);
    private readonly Lock _registrationGate = new();

    public void RegisterContract(VKAIEidosResponseContract contract)
    {
        VKGuard.NotNull(contract);

        var versionedKey = BuildVersionedKey(contract.ContractName, contract.Version);
        lock (_registrationGate)
        {
            _versionedRegistry.Set(versionedKey, contract);
            _defaultRegistry.Set(contract.ContractName, contract);
        }
    }

    public Task<VKResult<VKAIEidosResponseContract>> ResolveForContextAsync(
        string contractName,
        string? version = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(contractName);
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.IsNullOrWhiteSpace(version))
        {
            if (_versionedRegistry.TryGetValue(BuildVersionedKey(contractName, version), out var versionedContract))
            {
                return Task.FromResult(VKResult.Success(versionedContract));
            }

            return Task.FromResult(VKResult.Failure<VKAIEidosResponseContract>(
                VKAIEidosErrors.Schema.ContractNotFound($"{contractName}:{version}")));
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
        cancellationToken.ThrowIfCancellationRequested();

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

    private static string BuildVersionedKey(string contractName, string version)
        => $"{contractName}:{version}";
}
