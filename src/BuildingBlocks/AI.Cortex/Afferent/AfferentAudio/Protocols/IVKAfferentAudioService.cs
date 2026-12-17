using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

public interface IVKAfferentAudioService
{
    Task<VKResult<string>> TranscribeAsync(Stream audioStream, CancellationToken cancellationToken = default);
}
