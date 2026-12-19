using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// Thread-safe AsyncLocal based test identity context provider for simulating current Tenant and User.
/// </summary>
public sealed class VKTestIdentityContext
{
    private static readonly AsyncLocal<IDisposable?> _activeScope = new();

    /// <summary>
    /// Gets the current ambient TenantId, or default if unassigned.
    /// </summary>
    public static VKTenantId TenantId => VKAmbientExecutionContext.Current?.TenantId ?? VKTenantId.Default;

    /// <summary>
    /// Gets the current ambient UserId, or anonymous if unassigned.
    /// </summary>
    public static VKUserId UserId => VKAmbientExecutionContext.Current?.UserId ?? VKUserId.Anonymous;

    /// <summary>
    /// Sets the ambient TenantId for the current async flow and returns a disposable scope to revert it.
    /// </summary>
    public static IDisposable SetTenant(VKTenantId tenantId)
    {
        var scope = VKAmbientExecutionContext.BeginScope(tenantId);
        _activeScope.Value = scope;
        return scope;
    }

    /// <summary>
    /// Sets the ambient UserId for the current async flow and returns a disposable scope to revert it.
    /// </summary>
    public static IDisposable SetUser(VKUserId userId)
    {
        var scope = VKAmbientExecutionContext.BeginScope(userId);
        _activeScope.Value = scope;
        return scope;
    }

    /// <summary>
    /// Resets the ambient execution context.
    /// </summary>
    public static void Reset()
    {
        if (_activeScope.Value is not null)
        {
            _activeScope.Value.Dispose();
            _activeScope.Value = null;
        }
    }
}
