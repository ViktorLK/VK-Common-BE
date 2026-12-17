using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentText.Internal;

internal sealed class DefaultTextSplitter : IVKTextSplitter
{
    private readonly VKAfferentTextOptions _options;

    public DefaultTextSplitter(VKAfferentTextOptions options)
    {
        _options = VKGuard.NotNull(options);
    }

    public Task<VKResult<IReadOnlyList<string>>> SplitTextAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (text is null)
        {
            return Task.FromResult(VKResult.Success<IReadOnlyList<string>>([]));
        }

        if (text.Length > _options.MaxInputLength)
        {
            return Task.FromResult(VKResult.Failure<IReadOnlyList<string>>(AfferentTextErrors.InputTooLong));
        }

        var processedText = text;
        if (_options.EnableUnicodeNormalization)
        {
            try
            {
                var normForm = Enum.TryParse<NormalizationForm>(_options.NormalizationForm, out var form)
                    ? form
                    : NormalizationForm.FormC;
                processedText = processedText.Normalize(normForm);
            }
            catch (Exception)
            {
                return Task.FromResult(VKResult.Failure<IReadOnlyList<string>>(AfferentTextErrors.NormalizationFailed));
            }
        }

        if (_options.EnableWhitespaceTrimming)
        {
            processedText = processedText.Trim();
        }

        var chunks = new List<string>();
        var paragraphs = processedText.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var paragraph in paragraphs)
        {
            var trimmed = paragraph.Trim();
            if (!string.IsNullOrEmpty(trimmed))
            {
                chunks.Add(trimmed);
            }
        }

        IReadOnlyList<string> result = chunks;
        return Task.FromResult(VKResult.Success(result));
    }
}
