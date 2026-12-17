using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Situation.Internal;

/// <summary>
/// Thread-safe in-memory implementation of <see cref="IVKSituationRepository"/>.
/// Follows AP.01 (sealed class default) and CS.03.
/// </summary>
internal sealed class InMemorySituationRepository : VKInMemoryAggregateRepository<VKSituationPresence, VKSituationId>, IVKSituationRepository
{
    public InMemorySituationRepository()
    {
    }

    protected override VKError GetNotFoundError(VKSituationId id) => VKSituationErrors.NotFound;

    protected override VKError GetAlreadyExistsError(VKSituationId id) => VKSituationErrors.AlreadyExists;
}
