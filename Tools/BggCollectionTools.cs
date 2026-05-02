using AgenticAIBGGBrowser.Bgg;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text;

namespace AgenticAIBGGBrowser.Tools;

[McpServerToolType]
public class BggCollectionTools(BggClient bgg)
{
    [McpServerTool, Description("Get a user's BGG board game collection. Returns owned games with player count range, playtime range, community rating, and number of times played. Results are sorted by rating descending.")]
    public async Task<string> get_collection(
        [Description("BGG username")] string username,
        [Description("Only return games marked as owned (default true)")] bool owned_only = true,
        [Description("Exclude expansion packs (default true)")] bool exclude_expansions = true,
        CancellationToken ct = default)
    {
        List<BggCollectionItem> items;
        try { items = await bgg.GetCollectionAsync(username, owned_only, exclude_expansions, ct); }
        catch (Exception ex) { return $"Error fetching collection: {ex.Message}"; }

        if (items.Count == 0)
            return $"No games found in {username}'s collection with those filters.";

        var sb = new StringBuilder();
        sb.AppendLine($"{username}'s collection — {items.Count} game(s), sorted by BGG rating:");
        sb.AppendLine();

        foreach (var g in items.OrderByDescending(g => g.AverageRating))
        {
            var userRating = g.UserRating > 0 ? $"  ★{g.UserRating:F0}" : "";
            sb.AppendLine($"[{g.Id}] {g.Name}{(g.Year.HasValue ? $" ({g.Year})" : "")}");
            sb.AppendLine($"  {g.MinPlayers}–{g.MaxPlayers}p | {g.MinPlaytime}–{g.MaxPlaytime}min | BGG {g.AverageRating:F2}{userRating} | {g.NumPlays} play(s)");
        }
        return sb.ToString();
    }

    [McpServerTool, Description("Get recent play logs for a BGG user — which games they played, on what date, and for how long.")]
    public async Task<string> get_user_plays(
        [Description("BGG username")] string username,
        [Description("Maximum number of play records to return (default 50)")] int limit = 50,
        CancellationToken ct = default)
    {
        List<BggPlay> plays;
        try { plays = await bgg.GetUserPlaysAsync(username, limit, ct); }
        catch (Exception ex) { return $"Error fetching plays: {ex.Message}"; }

        if (plays.Count == 0)
            return $"No play logs found for {username}.";

        var sb = new StringBuilder();
        sb.AppendLine($"Recent plays for {username} ({plays.Count} records):");
        foreach (var p in plays)
        {
            var qty = p.Quantity > 1 ? $" ×{p.Quantity}" : "";
            var len = p.Length > 0 ? $"  ({p.Length} min)" : "";
            sb.AppendLine($"  {p.Date}  {p.GameName}{qty}{len}  [id:{p.GameId}]");
        }
        return sb.ToString();
    }
}
