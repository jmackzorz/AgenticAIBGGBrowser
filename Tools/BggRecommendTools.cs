using AgenticAIBGGBrowser.Bgg;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text;

namespace AgenticAIBGGBrowser.Tools;

[McpServerToolType]
public class BggRecommendTools(BggClient bgg)
{
    [McpServerTool, Description(
        "Recommend games to play from a user's BGG collection filtered by player count, time budget, and optionally complexity weight. " +
        "When max_weight is provided the tool fetches full game details (cached) to filter by complexity. " +
        "Results are ranked by the user's own rating first, BGG community average as fallback.")]
    public async Task<string> recommend_to_play(
        [Description("BGG username whose collection to search")] string username,
        [Description("Exact number of players in tonight's session")] int players,
        [Description("Hard ceiling on playtime in minutes")] int max_minutes,
        [Description("Maximum complexity weight on the BGG 1–5 scale. Omit to skip complexity filtering.")] double? max_weight = null,
        [Description("How many recommendations to return (default 5)")] int top_n = 5,
        CancellationToken ct = default)
    {
        var collection = await bgg.GetCollectionAsync(username, ownedOnly: true, excludeExpansions: true, ct);

        // Basic structural filters — no network calls needed.
        var candidates = collection
            .Where(g => g.MinPlayers <= players && g.MaxPlayers >= players)
            .Where(g => g.MaxPlaytime <= max_minutes || g.MinPlaytime <= max_minutes)
            .ToList();

        if (candidates.Count == 0)
            return $"No games in {username}'s collection support {players} player(s) within {max_minutes} minutes.";

        // Weight filter requires fetching /thing for each candidate (results are cached).
        List<(BggCollectionItem Item, BggGame? Details)> enriched = [];
        if (max_weight.HasValue)
        {
            foreach (var item in candidates)
            {
                var details = await bgg.GetGameAsync(item.Id, ct);
                if (details == null || details.AverageWeight == 0 || details.AverageWeight <= max_weight.Value)
                    enriched.Add((item, details));
            }
        }
        else
        {
            enriched.AddRange(candidates.Select(c => (c, (BggGame?)null)));
        }

        if (enriched.Count == 0)
            return $"No games matched all filters (players: {players}, max minutes: {max_minutes}, max weight: {max_weight:F1}).";

        var ranked = enriched
            .OrderByDescending(e => e.Item.UserRating > 0 ? e.Item.UserRating : e.Item.AverageRating)
            .Take(top_n)
            .ToList();

        var sb = new StringBuilder();
        sb.Append($"Top {ranked.Count} pick(s) from {username}'s collection for {players} player(s), ≤{max_minutes} min");
        if (max_weight.HasValue) sb.Append($", complexity ≤{max_weight:F1}");
        sb.AppendLine(":");
        sb.AppendLine();

        for (int i = 0; i < ranked.Count; i++)
        {
            var (item, details) = ranked[i];
            var ratingLabel = item.UserRating > 0
                ? $"your rating {item.UserRating:F0}/10"
                : $"BGG {item.AverageRating:F2}";
            var weightLabel = details != null && details.AverageWeight > 0
                ? $"  weight {details.AverageWeight:F1}/5"
                : "";
            var playsLabel = item.NumPlays switch
            {
                0 => "never played",
                1 => "1 play",
                _ => $"{item.NumPlays} plays"
            };

            sb.AppendLine($"{i + 1}. {item.Name}{(item.Year.HasValue ? $" ({item.Year})" : "")}  [id:{item.Id}]");
            sb.AppendLine($"   {item.MinPlayers}–{item.MaxPlayers}p | {item.MinPlaytime}–{item.MaxPlaytime}min | {ratingLabel}{weightLabel} | {playsLabel}");
        }
        return sb.ToString();
    }
}
