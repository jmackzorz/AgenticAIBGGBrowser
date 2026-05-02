using AgenticAIBGGBrowser.Bgg;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text;

namespace AgenticAIBGGBrowser.Tools;

[McpServerToolType]
public class BggSearchTools(BggClient bgg)
{
    [McpServerTool, Description("Search BoardGameGeek for board games by name. Returns up to 20 matching games with their IDs, names, and publication years. Use the ID with get_game to fetch full details.")]
    public async Task<string> search_games(
        [Description("The game name or keyword to search for")] string query,
        [Description("If true, only return exact name matches")] bool exact = false,
        CancellationToken ct = default)
    {
        List<BggSearchResult> results;
        try { results = await bgg.SearchGamesAsync(query, exact, ct); }
        catch (Exception ex) { return $"Error searching BGG: {ex.Message}"; }

        if (results.Count == 0)
            return "No games found matching that query.";

        var sb = new StringBuilder();
        sb.AppendLine($"Found {results.Count} game(s) matching \"{query}\":");
        foreach (var r in results.Take(20))
            sb.AppendLine($"  [{r.Id}] {r.Name}{(r.Year.HasValue ? $" ({r.Year})" : "")}");
        if (results.Count > 20)
            sb.AppendLine($"  ... and {results.Count - 20} more. Refine your search or use exact=true.");
        return sb.ToString();
    }

    [McpServerTool, Description("Get full details for a board game by its BGG ID: mechanics, complexity weight (1-5), community rating, player count, playtime, categories, and designers.")]
    public async Task<string> get_game(
        [Description("The BGG game ID (from search_games or get_collection)")] int id,
        CancellationToken ct = default)
    {
        var game = await bgg.GetGameAsync(id, ct);
        if (game == null)
            return $"No game found with ID {id}.";

        var sb = new StringBuilder();
        sb.AppendLine($"{game.Name}{(game.Year.HasValue ? $" ({game.Year})" : "")}");
        sb.AppendLine($"BGG Rank:    {(game.BoardGameRank.HasValue ? $"#{game.BoardGameRank}" : "Not Ranked")}");
        sb.AppendLine($"Rating:      {game.AverageRating:F2} avg  |  {game.BayesAverage:F2} Bayes");
        sb.AppendLine($"Complexity:  {game.AverageWeight:F2}/5");
        sb.AppendLine($"Players:     {game.MinPlayers}–{game.MaxPlayers}");
        sb.AppendLine($"Playtime:    {game.MinPlaytime}–{game.MaxPlaytime} min");
        if (game.Designers.Count > 0)
            sb.AppendLine($"Designers:   {string.Join(", ", game.Designers)}");
        if (game.Categories.Count > 0)
            sb.AppendLine($"Categories:  {string.Join(", ", game.Categories)}");
        if (game.Mechanics.Count > 0)
            sb.AppendLine($"Mechanics:   {string.Join(", ", game.Mechanics)}");
        if (!string.IsNullOrWhiteSpace(game.Description))
        {
            var desc = game.Description.Length > 600
                ? game.Description[..600] + "…"
                : game.Description;
            sb.AppendLine();
            sb.AppendLine(desc);
        }
        return sb.ToString();
    }

    [McpServerTool, Description("Get the current BGG Hotness list — the 50 most trending board games right now.")]
    public async Task<string> get_hotness(CancellationToken ct = default)
    {
        var items = await bgg.GetHotnessAsync(ct);
        if (items.Count == 0)
            return "Could not retrieve the hotness list.";

        var sb = new StringBuilder();
        sb.AppendLine("BGG Hotness — Top Trending Games:");
        foreach (var item in items)
            sb.AppendLine($"  #{item.Rank} [{item.Id}] {item.Name}{(item.Year.HasValue ? $" ({item.Year})" : "")}");
        return sb.ToString();
    }
}
