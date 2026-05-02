# BGG MCP Server

A **Model Context Protocol (MCP) server** that gives Claude Desktop the ability to browse, search, and reason about board games using the [BoardGameGeek](https://boardgamegeek.com) public XML API. Ask Claude natural-language questions about your collection, get personalized game recommendations, and explore the BGG catalog — all without leaving your AI chat window.

---

## What It Does

Once registered with Claude Desktop, this server exposes a set of tools that Claude can call on your behalf:

| Tool | Description |
|---|---|
| `search_games` | Search BGG by game name; returns matching titles with IDs and years |
| `get_game` | Full game details — mechanics, complexity weight, rating, player count, playtime, designers |
| `get_hotness` | The 50 most trending games on BGG right now |
| `get_collection` | A user's owned game collection with ratings, playtime, and play counts |
| `get_user_plays` | Recent play log — which games were played, when, and for how long |
| `recommend_to_play` | Filter a collection by player count, time budget, and complexity; ranked by rating |

### Example Prompts

> *"What should I play tonight from my BGG collection with 4 players in under 90 minutes?"*

> *"Find me a heavy euro game under 2 hours that I haven't played recently."*

> *"What are the top trending games on BGG right now, and do I own any of them?"*

Claude chains the tools together automatically — pulling your collection, fetching game details, filtering by your criteria, and surfacing the best matches.

---

## Architecture

```
AgenticAIBGGBrowser/
├── Program.cs                    # MCP host setup, DI wiring, stdio transport
├── Bgg/
│   ├── BggClient.cs              # BGG XML API wrapper (throttled, cached, 202-poll)
│   └── Models.cs                 # Record types: BggGame, BggCollectionItem, BggPlay, etc.
└── Tools/
    ├── BggSearchTools.cs         # search_games · get_game · get_hotness
    ├── BggCollectionTools.cs     # get_collection · get_user_plays
    ├── BggRecommendTools.cs      # recommend_to_play
    └── BggDiagnosticTools.cs     # diagnose_bgg (raw HTTP response for debugging)
```

### Key Implementation Details

**202 Polling** — BGG's `/collection` endpoint queues the first request server-side and returns `HTTP 202 Accepted`. The client polls the same URL every 3 seconds until a `200 OK` is returned (typically within 2–8 seconds).

**Rate Limiting** — A `SemaphoreSlim` throttle enforces a minimum 1-second gap between requests, keeping the server polite toward BGG's infrastructure.

**Caching** — Game details (`/thing`) are cached for 6 hours and collection data for 30 minutes via `IMemoryCache`, so repeated tool calls are fast and don't hammer the API.

**Complexity Filtering** — BGG only exposes a game's weight (complexity score) on the `/thing` endpoint, not the collection endpoint. The `recommend_to_play` tool lazily fetches and caches game details only for candidates that pass the player count and playtime filters first.

---

## Technology Stack

| Layer | Technology |
|---|---|
| Language | C# 13 / .NET 9 |
| MCP Framework | [ModelContextProtocol](https://github.com/modelcontextprotocol/csharp-sdk) 1.2.0 |
| Host | `Microsoft.Extensions.Hosting` |
| HTTP | `HttpClient` via `IHttpClientFactory` |
| Caching | `Microsoft.Extensions.Caching.Memory` |
| Data | BGG XML API v2 (`xmlapi2`) parsed with `System.Xml.Linq` |
| Transport | MCP stdio (JSON-RPC 2.0 over stdin/stdout) |
| AI Client | Claude Desktop |

---

## Setup

### Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- [Claude Desktop](https://claude.ai/download)

### Build

```bash
git clone https://github.com/yourusername/AgenticAIBGGBrowser
cd AgenticAIBGGBrowser
dotnet build -c Release
```

### Register with Claude Desktop

Add the following to your `claude_desktop_config.json`:

**Windows (Store/MSIX install):**
```
%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude_desktop_config.json
```

**Windows (standard install):**
```
%APPDATA%\Claude\claude_desktop_config.json
```

```json
{
  "mcpServers": {
    "bgg": {
      "command": "C:\\Program Files\\dotnet\\dotnet.exe",
      "args": [
        "run",
        "--no-build",
        "-c", "Release",
        "--project",
        "C:\\path\\to\\AgenticAIBGGBrowser"
      ]
    }
  }
}
```

Restart Claude Desktop. The server connects over stdio automatically on startup.

> **Note:** Run `dotnet build -c Release` from the project folder after any code changes before restarting Claude Desktop, since `--no-build` skips compilation to keep the startup clean.

---

## BGG API Reference

This server wraps the public [BGG XML API v2](https://boardgamegeek.com/wiki/page/BGG_XML_API2). No API key or authentication is required. Please be respectful of BGG's servers — the built-in throttle keeps requests to ~1/second.
