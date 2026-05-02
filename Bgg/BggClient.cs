using Microsoft.Extensions.Caching.Memory;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace AgenticAIBGGBrowser.Bgg;

public class BggClient(HttpClient http, IMemoryCache cache)
{
    private readonly SemaphoreSlim _throttle = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;
    private static readonly TimeSpan RequestInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan GameCacheTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan CollectionCacheTtl = TimeSpan.FromMinutes(30);

    private async Task<XDocument> FetchXmlAsync(string path, CancellationToken ct)
    {
        await _throttle.WaitAsync(ct);
        try
        {
            var elapsed = DateTime.UtcNow - _lastRequest;
            if (elapsed < RequestInterval)
                await Task.Delay(RequestInterval - elapsed, ct);

            var response = await http.GetAsync(path, ct);
            _lastRequest = DateTime.UtcNow;
            response.EnsureSuccessStatusCode();
            return XDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        }
        finally
        {
            _throttle.Release();
        }
    }

    // BGG returns 202 on first collection request and queues it server-side; poll until 200.
    private async Task<XDocument> FetchCollectionXmlAsync(string path, CancellationToken ct)
    {
        for (int i = 0; i < 12; i++)
        {
            HttpStatusCode status;
            string? body = null;

            await _throttle.WaitAsync(ct);
            try
            {
                var elapsed = DateTime.UtcNow - _lastRequest;
                if (elapsed < RequestInterval)
                    await Task.Delay(RequestInterval - elapsed, ct);

                var response = await http.GetAsync(path, ct);
                _lastRequest = DateTime.UtcNow;
                status = response.StatusCode;

                if (status == HttpStatusCode.OK)
                    body = await response.Content.ReadAsStringAsync(ct);
                else if (status != HttpStatusCode.Accepted)
                    throw new HttpRequestException($"BGG returned unexpected status {(int)status} for collection request.");
            }
            finally
            {
                _throttle.Release();
            }

            if (body != null)
                return XDocument.Parse(body);

            // 202: release the throttle first, then wait before retrying.
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
        throw new TimeoutException("BGG collection request timed out after 12 attempts (~36 s). Try again in a moment.");
    }

    public async Task<List<BggSearchResult>> SearchGamesAsync(string query, bool exact = false, CancellationToken ct = default)
    {
        var exactParam = exact ? "&exact=1" : "";
        var doc = await FetchXmlAsync($"search?query={Uri.EscapeDataString(query)}&type=boardgame{exactParam}", ct);

        return doc.Root?
            .Elements("item")
            .Select(item => new BggSearchResult(
                Id: (int)item.Attribute("id")!,
                Name: item.Element("name")?.Attribute("value")?.Value ?? "",
                Year: TryParseInt(item.Element("yearpublished")?.Attribute("value")?.Value)
            ))
            .ToList() ?? [];
    }

    public async Task<BggGame?> GetGameAsync(int id, CancellationToken ct = default)
    {
        var cacheKey = $"game:{id}";
        if (cache.TryGetValue(cacheKey, out BggGame? cached))
            return cached;

        var doc = await FetchXmlAsync($"thing?id={id}&stats=1", ct);
        var item = doc.Root?.Element("item");
        if (item == null) return null;

        var ratings = item.Element("statistics")?.Element("ratings");
        var rankValue = ratings?.Element("ranks")
            ?.Elements("rank")
            .FirstOrDefault(r => r.Attribute("name")?.Value == "boardgame")
            ?.Attribute("value")?.Value;

        var game = new BggGame(
            Id: id,
            Name: item.Elements("name")
                .FirstOrDefault(n => n.Attribute("type")?.Value == "primary")
                ?.Attribute("value")?.Value ?? "",
            Year: TryParseInt(item.Element("yearpublished")?.Attribute("value")?.Value),
            Description: item.Element("description")?.Value ?? "",
            MinPlayers: TryParseInt(item.Element("minplayers")?.Attribute("value")?.Value) ?? 1,
            MaxPlayers: TryParseInt(item.Element("maxplayers")?.Attribute("value")?.Value) ?? 1,
            MinPlaytime: TryParseInt(item.Element("minplaytime")?.Attribute("value")?.Value) ?? 0,
            MaxPlaytime: TryParseInt(item.Element("maxplaytime")?.Attribute("value")?.Value) ?? 0,
            AverageRating: TryParseDouble(ratings?.Element("average")?.Attribute("value")?.Value) ?? 0,
            BayesAverage: TryParseDouble(ratings?.Element("bayesaverage")?.Attribute("value")?.Value) ?? 0,
            BoardGameRank: rankValue is not null and not "Not Ranked" ? TryParseInt(rankValue) : null,
            AverageWeight: TryParseDouble(ratings?.Element("averageweight")?.Attribute("value")?.Value) ?? 0,
            Mechanics: item.Elements("link")
                .Where(l => l.Attribute("type")?.Value == "boardgamemechanic")
                .Select(l => l.Attribute("value")?.Value ?? "")
                .Where(v => v.Length > 0).ToList(),
            Categories: item.Elements("link")
                .Where(l => l.Attribute("type")?.Value == "boardgamecategory")
                .Select(l => l.Attribute("value")?.Value ?? "")
                .Where(v => v.Length > 0).ToList(),
            Designers: item.Elements("link")
                .Where(l => l.Attribute("type")?.Value == "boardgamedesigner")
                .Select(l => l.Attribute("value")?.Value ?? "")
                .Where(v => v.Length > 0).ToList()
        );

        cache.Set(cacheKey, game, GameCacheTtl);
        return game;
    }

    public async Task<List<BggCollectionItem>> GetCollectionAsync(
        string username,
        bool ownedOnly = true,
        bool excludeExpansions = true,
        CancellationToken ct = default)
    {
        var cacheKey = $"collection:{username}:{ownedOnly}:{excludeExpansions}";
        if (cache.TryGetValue(cacheKey, out List<BggCollectionItem>? cached))
            return cached!;

        var url = $"collection?username={Uri.EscapeDataString(username)}&stats=1";
        if (ownedOnly) url += "&own=1";
        if (excludeExpansions) url += "&excludesubtype=boardgameexpansion";

        var doc = await FetchCollectionXmlAsync(url, ct);

        var items = doc.Root?
            .Elements("item")
            .Select(item =>
            {
                var stats = item.Element("stats");
                var rating = stats?.Element("rating");
                return new BggCollectionItem(
                    Id: TryParseInt(item.Attribute("objectid")?.Value) ?? 0,
                    Name: item.Element("name")?.Value ?? "",
                    Year: TryParseInt(item.Element("yearpublished")?.Value),
                    MinPlayers: TryParseInt(stats?.Attribute("minplayers")?.Value) ?? 1,
                    MaxPlayers: TryParseInt(stats?.Attribute("maxplayers")?.Value) ?? 1,
                    MinPlaytime: TryParseInt(stats?.Attribute("minplaytime")?.Value) ?? 0,
                    MaxPlaytime: TryParseInt(stats?.Attribute("maxplaytime")?.Value) ?? 0,
                    UserRating: TryParseDouble(rating?.Attribute("value")?.Value) ?? 0,
                    AverageRating: TryParseDouble(rating?.Element("average")?.Attribute("value")?.Value) ?? 0,
                    NumPlays: TryParseInt(item.Element("numplays")?.Value) ?? 0,
                    Owned: item.Element("status")?.Attribute("own")?.Value == "1"
                );
            })
            .ToList() ?? [];

        cache.Set(cacheKey, items, CollectionCacheTtl);
        return items;
    }

    public async Task<List<BggPlay>> GetUserPlaysAsync(string username, int limit = 50, CancellationToken ct = default)
    {
        var doc = await FetchXmlAsync($"plays?username={Uri.EscapeDataString(username)}", ct);

        return doc.Root?
            .Elements("play")
            .Take(limit)
            .Select(play =>
            {
                var gameItem = play.Element("item");
                return new BggPlay(
                    Id: TryParseInt(play.Attribute("id")?.Value) ?? 0,
                    GameName: gameItem?.Attribute("name")?.Value ?? "",
                    GameId: TryParseInt(gameItem?.Attribute("objectid")?.Value) ?? 0,
                    Date: play.Attribute("date")?.Value ?? "",
                    Quantity: TryParseInt(play.Attribute("quantity")?.Value) ?? 1,
                    Length: TryParseInt(play.Attribute("length")?.Value) ?? 0
                );
            })
            .ToList() ?? [];
    }

    public async Task<List<BggHotItem>> GetHotnessAsync(CancellationToken ct = default)
    {
        const string cacheKey = "hotness";
        if (cache.TryGetValue(cacheKey, out List<BggHotItem>? cached))
            return cached!;

        var doc = await FetchXmlAsync("hot?type=boardgame", ct);

        var items = doc.Root?
            .Elements("item")
            .Select(item => new BggHotItem(
                Rank: TryParseInt(item.Attribute("rank")?.Value) ?? 0,
                Id: TryParseInt(item.Attribute("id")?.Value) ?? 0,
                Name: item.Element("name")?.Attribute("value")?.Value ?? "",
                Year: TryParseInt(item.Element("yearpublished")?.Attribute("value")?.Value)
            ))
            .ToList() ?? [];

        cache.Set(cacheKey, items, TimeSpan.FromMinutes(30));
        return items;
    }

    public async Task<string> DiagnoseCollectionAsync(string username, CancellationToken ct = default)
    {
        var url = $"collection?username={Uri.EscapeDataString(username)}&stats=1&own=1&excludesubtype=boardgameexpansion";
        var sb = new StringBuilder();
        sb.AppendLine($"GET https://boardgamegeek.com/xmlapi2/{url}");
        sb.AppendLine();

        try
        {
            var response = await http.GetAsync(url, ct);
            sb.AppendLine($"Status: {(int)response.StatusCode} {response.StatusCode}");
            sb.AppendLine("Response Headers:");
            foreach (var h in response.Headers)
                sb.AppendLine($"  {h.Key}: {string.Join(", ", h.Value)}");
            sb.AppendLine();
            var body = await response.Content.ReadAsStringAsync(ct);
            sb.AppendLine($"Body (first 1000 chars):");
            sb.AppendLine(body.Length > 1000 ? body[..1000] : body);
        }
        catch (Exception ex)
        {
            sb.AppendLine($"Exception: {ex.GetType().Name}: {ex.Message}");
        }

        return sb.ToString();
    }

    private static int? TryParseInt(string? s) =>
        int.TryParse(s, out var v) ? v : null;

    private static double? TryParseDouble(string? s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
}
