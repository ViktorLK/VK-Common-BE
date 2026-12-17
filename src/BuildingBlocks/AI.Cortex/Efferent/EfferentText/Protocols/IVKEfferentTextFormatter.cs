using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

public interface IVKEfferentTextFormatter
{
    Task<VKResult<string>> FormatOutputAsync(string text, CancellationToken cancellationToken = default);
}
