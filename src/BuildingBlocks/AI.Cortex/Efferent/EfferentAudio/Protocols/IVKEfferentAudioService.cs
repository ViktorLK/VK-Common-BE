using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

public interface IVKEfferentAudioService
{
    Task<VKResult<Stream>> SynthesizeAsync(string text, CancellationToken cancellationToken = default);
}
