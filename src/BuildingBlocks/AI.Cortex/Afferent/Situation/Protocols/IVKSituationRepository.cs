using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain repository interface for managing <see cref="VKSituationPresence"/> persistence.
/// Follows AP.01 and AP.03, mirroring IVKProfileRepository.
/// </summary>
public interface IVKSituationRepository : IVKRepository<VKSituationPresence, VKSituationId>
{
}
