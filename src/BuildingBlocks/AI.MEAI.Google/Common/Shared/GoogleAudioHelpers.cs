using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

internal static class GoogleAudioHelpers
{
    internal const string DefaultSttModelId = "gemini-2.5-flash";
    internal const string DefaultTtsModelId = "gemini-2.5-flash-preview-tts";
    internal const string DefaultTtsVoiceName = "Kore";
    internal const int DefaultPcmSampleRate = 24000;

    internal static string NormalizeModelName(string modelId)
    {
        var trimmed = modelId.Trim();
        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? trimmed["models/".Length..]
            : trimmed;
    }

    internal static string NormalizeBaseUri(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return GoogleProviderConstants.DefaultBaseEndpoint;
        }

        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1beta".Length];
        }
        else if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1".Length];
        }

        return trimmed.TrimEnd('/');
    }

    internal static string? ReadRetryAfterMs(HttpResponseHeaders headers)
    {
        if (headers.TryGetValues("retry-after-ms", out var msValues))
        {
            return msValues.FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v));
        }

        return null;
    }

    internal static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream ms && ms.TryGetBuffer(out ArraySegment<byte> segment))
        {
            var remaining = (int)(ms.Length - ms.Position);
            if (remaining <= 0)
            {
                return [];
            }

            var copy = new byte[remaining];
            Buffer.BlockCopy(segment.Array!, segment.Offset + (int)ms.Position, copy, 0, remaining);
            ms.Position = ms.Length;
            return copy;
        }

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return buffer.ToArray();
    }

    internal static string DetectAudioMimeType(ReadOnlySpan<byte> audioBytes, string? explicitMimeType = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitMimeType))
        {
            return explicitMimeType.Trim();
        }

        if (audioBytes.Length >= 4)
        {
            // WAV: "RIFF"
            if (audioBytes[0] == 0x52 && audioBytes[1] == 0x49 && audioBytes[2] == 0x46 && audioBytes[3] == 0x46)
            {
                return "audio/wav";
            }

            // OGG: "OggS"
            if (audioBytes[0] == 0x4F && audioBytes[1] == 0x67 && audioBytes[2] == 0x67 && audioBytes[3] == 0x53)
            {
                return "audio/ogg";
            }

            // FLAC: "fLaC"
            if (audioBytes[0] == 0x66 && audioBytes[1] == 0x4C && audioBytes[2] == 0x61 && audioBytes[3] == 0x43)
            {
                return "audio/flac";
            }

            // MP3: "ID3" or MPEG frame sync 0xFF 0xFB / 0xFF 0xF3 / 0xFF 0xF2
            if ((audioBytes[0] == 0x49 && audioBytes[1] == 0x44 && audioBytes[2] == 0x33) ||
                (audioBytes[0] == 0xFF && (audioBytes[1] & 0xE0) == 0xE0))
            {
                return "audio/mp3";
            }
        }

        return "audio/wav";
    }

    internal static bool IsRawPcmMimeType(string? mimeType)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            return true;
        }

        return mimeType.Contains("audio/L16", StringComparison.OrdinalIgnoreCase) ||
               mimeType.Contains("audio/pcm", StringComparison.OrdinalIgnoreCase) ||
               mimeType.Contains("codec=pcm", StringComparison.OrdinalIgnoreCase);
    }

    internal static int ParsePcmSampleRate(string? mimeType, int defaultRate = DefaultPcmSampleRate)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            return defaultRate;
        }

        const string ratePrefix = "rate=";
        var idx = mimeType.IndexOf(ratePrefix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return defaultRate;
        }

        var start = idx + ratePrefix.Length;
        var end = start;
        while (end < mimeType.Length && char.IsDigit(mimeType[end]))
        {
            end++;
        }

        return int.TryParse(mimeType[start..end], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : defaultRate;
    }

    /// <summary>
    /// Wraps raw signed 16-bit little-endian PCM bytes in a standard 44-byte RIFF/WAVE container header.
    /// </summary>
    internal static byte[] WrapPcmAsWav(
        ReadOnlySpan<byte> pcmData,
        int sampleRate = DefaultPcmSampleRate,
        short channels = 1,
        short bitsPerSample = 16)
    {
        var byteRate = sampleRate * channels * (bitsPerSample / 8);
        var blockAlign = (short)(channels * (bitsPerSample / 8));
        var dataSize = pcmData.Length;
        var wav = new byte[44 + dataSize];
        var span = wav.AsSpan();

        // RIFF header
        "RIFF"u8.CopyTo(span[0..4]);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..8], 36 + dataSize);
        "WAVE"u8.CopyTo(span[8..12]);

        // fmt subchunk
        "fmt "u8.CopyTo(span[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..20], 16); // PCM subchunk size
        BinaryPrimitives.WriteInt16LittleEndian(span[20..22], 1);  // AudioFormat = 1 (PCM)
        BinaryPrimitives.WriteInt16LittleEndian(span[22..24], channels);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..32], byteRate);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..34], blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..36], bitsPerSample);

        // data subchunk
        "data"u8.CopyTo(span[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..44], dataSize);
        pcmData.CopyTo(span[44..]);

        return wav;
    }
}
