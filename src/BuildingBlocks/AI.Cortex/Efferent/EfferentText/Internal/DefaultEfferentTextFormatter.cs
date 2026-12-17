using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentText.Internal;

internal sealed class DefaultEfferentTextFormatter : IVKEfferentTextFormatter
{
    private readonly VKEfferentTextOptions _options;

    public DefaultEfferentTextFormatter(VKEfferentTextOptions options)
    {
        _options = VKGuard.NotNull(options);
    }

    public Task<VKResult<string>> FormatOutputAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        var processed = text;

        if (_options.TrimWhitespace)
        {
            processed = processed.Trim();
        }

        return Task.FromResult(VKResult.Success(processed));
    }
}
