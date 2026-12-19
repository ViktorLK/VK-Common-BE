using System.Text.Json;
using VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Models;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Fixtures;

/// <summary>
/// Loads labeled intent evaluation cases from JSON using <see cref="JsonDocument"/> without reflection.
/// </summary>
internal static class IntentEvalDatasetLoader
{
    public static IReadOnlyList<IntentEvalCase> LoadFromFile(string filePath)
    {
        VKGuard.NotNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Eval dataset file not found: '{filePath}'.", filePath);
        }

        using var stream = File.OpenRead(filePath);
        using var document = JsonDocument.Parse(stream);

        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Eval dataset root must be a JSON array in '{filePath}'.");
        }

        var cases = new List<IntentEvalCase>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var id = item.GetProperty("id").GetString()
                ?? throw new InvalidDataException("Eval case is missing 'id'.");
            var category = item.GetProperty("category").GetString()
                ?? throw new InvalidDataException($"Eval case '{id}' is missing 'category'.");
            var language = item.GetProperty("language").GetString()
                ?? throw new InvalidDataException($"Eval case '{id}' is missing 'language'.");
            var input = item.GetProperty("input").GetString()
                ?? throw new InvalidDataException($"Eval case '{id}' is missing 'input'.");

            var recentTurns = new List<IntentEvalHistoryTurn>();
            if (item.TryGetProperty("recentTurns", out var turnsElement) &&
                turnsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var turn in turnsElement.EnumerateArray())
                {
                    var role = turn.GetProperty("role").GetString() ?? "user";
                    var content = turn.GetProperty("content").GetString() ?? string.Empty;
                    recentTurns.Add(new IntentEvalHistoryTurn
                    {
                        Role = role,
                        Content = content
                    });
                }
            }

            cases.Add(new IntentEvalCase
            {
                Id = id,
                Category = category,
                Language = language,
                Input = input,
                RecentTurns = recentTurns,
                ExpectedShouldReply = item.GetProperty("expectedShouldReply").GetBoolean(),
                ExpectedNeedsRecall = item.GetProperty("expectedNeedsRecall").GetBoolean(),
                ExpectedNeedsTool = item.GetProperty("expectedNeedsTool").GetBoolean()
            });
        }

        return cases;
    }
}
