using System.Collections.Concurrent;
using System.Reflection;

namespace VK.Blocks.Testing;

/// <summary>
/// Specialized class fixture that automatically executes data setup and teardown defined by <typeparamref name="TData"/>.
/// Supports both <see cref="IVKClassDeclaredEntities"/> (yield return) and <see cref="IVKClassTestData"/> (async methods).
/// </summary>
/// <typeparam name="TData">The test data contract provider type.</typeparam>
public class VKClassDataFixture<TData> : VKClassFixture
{
    private List<object>? _cachedEntities;

    /// <inheritdoc />
    protected override async Task OnInitializeCoreAsync()
    {
        if (typeof(IVKClassDeclaredEntities).IsAssignableFrom(typeof(TData)))
        {
            var entities = TDataInvoker.GetSeedEntities<TData>().ToList();
            if (entities.Count > 0)
            {
                _cachedEntities = entities;
                if (this is IVKDeclaredEntityPersistenceStrategy persistence)
                {
                    await persistence.SaveEntitiesAsync(Services, entities).ConfigureAwait(false);
                }
            }
        }

        if (typeof(IVKClassTestData).IsAssignableFrom(typeof(TData)))
        {
            await TDataInvoker.InitializeDataAsync<TData>(Services).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override async Task OnDisposeCoreAsync()
    {
        if (typeof(IVKClassTestData).IsAssignableFrom(typeof(TData)))
        {
            await TDataInvoker.CleanupDataAsync<TData>(Services).ConfigureAwait(false);
        }

        if (_cachedEntities is { Count: > 0 } entities && this is IVKDeclaredEntityPersistenceStrategy persistence)
        {
            await persistence.DeleteEntitiesAsync(Services, entities).ConfigureAwait(false);
        }
    }

    private static class TDataInvoker
    {
        private static readonly ConcurrentDictionary<Type, MethodInfo?> _declaredEntitiesMethodCache = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo?> _initMethodCache = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo?> _cleanupMethodCache = new();

        public static IEnumerable<object> GetSeedEntities<T>()
        {
            if (!typeof(IVKClassDeclaredEntities).IsAssignableFrom(typeof(T)))
            {
                return [];
            }

            var method = _declaredEntitiesMethodCache.GetOrAdd(typeof(T), type =>
            {
                var map = type.GetInterfaceMap(typeof(IVKClassDeclaredEntities));
                return map.TargetMethods.Length > 0 ? map.TargetMethods[0] : null;
            });

            return method is not null ? (IEnumerable<object>)method.Invoke(null, null)! : [];
        }

        public static Task InitializeDataAsync<T>(IServiceProvider services, CancellationToken cancellationToken = default)
        {
            if (!typeof(IVKClassTestData).IsAssignableFrom(typeof(T)))
            {
                return Task.CompletedTask;
            }

            var method = _initMethodCache.GetOrAdd(typeof(T), type =>
            {
                var map = type.GetInterfaceMap(typeof(IVKClassTestData));
                for (var i = 0; i < map.InterfaceMethods.Length; i++)
                {
                    if (map.InterfaceMethods[i].Name == nameof(IVKClassTestData.InitializeDataAsync))
                    {
                        return map.TargetMethods[i];
                    }
                }
                return null;
            });

            return method is not null
                ? (Task)method.Invoke(null, [services, cancellationToken])!
                : Task.CompletedTask;
        }

        public static Task CleanupDataAsync<T>(IServiceProvider services, CancellationToken cancellationToken = default)
        {
            if (!typeof(IVKClassTestData).IsAssignableFrom(typeof(T)))
            {
                return Task.CompletedTask;
            }

            var method = _cleanupMethodCache.GetOrAdd(typeof(T), type =>
            {
                var map = type.GetInterfaceMap(typeof(IVKClassTestData));
                for (var i = 0; i < map.InterfaceMethods.Length; i++)
                {
                    if (map.InterfaceMethods[i].Name == nameof(IVKClassTestData.CleanupDataAsync))
                    {
                        return map.TargetMethods[i];
                    }
                }
                return null;
            });

            return method is not null
                ? (Task)method.Invoke(null, [services, cancellationToken])!
                : Task.CompletedTask;
        }
    }
}
