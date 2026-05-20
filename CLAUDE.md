# Project: AgenticAIBGGBrowser (BGG MCP Server)

## Overview
A C# MCP server that wraps the BoardGameGeek XML API v2 and exposes it as tools for Claude Desktop. Built as a portfolio demo of agentic AI — the flagship feature is `recommend_to_play`, which filters and ranks the user's owned collection by player count, time, and complexity.

## Stack
- Language:       C# 13 (.NET 9, nullable enabled)
- Runtime:        net9.0 console app (Exe output)
- Framework:      Microsoft.Extensions.Hosting 10.0.7
- Database:       none — IMemoryCache (in-process only)
- ORM/Query:      none — raw XML via System.Xml.Linq
- Auth:           none — BGG API is public; no credentials required
- Testing:        none currently
- Package mgr:    dotnet CLI / NuGet
- CI/CD:          none (.github/ exists but is empty)

## Project Structure
```
Program.cs              — Host setup, DI wiring, MCP stdio transport
Bgg/
  BggClient.cs          — Throttled HTTP client, 202 polling, IMemoryCache
  Models.cs             — Immutable record types for all BGG entities
Tools/
  BggSearchTools.cs     — search_games, get_game, get_hotness
  BggCollectionTools.cs — get_collection, get_user_plays
  BggRecommendTools.cs  — recommend_to_play
  BggDiagnosticTools.cs — diagnose_bgg (debug helper, raw HTTP inspection)
appsettings.json                — Logging config (min level: Warning)
appsettings.Development.json    — Dev overrides (min level: Information)
AgenticAIBGGBrowser.csproj
AgenticAIBGGBrowser.slnx
```

## Architecture Decisions
- **stdio transport only** — stdout must stay clean for MCP JSON-RPC; all logging is redirected to stderr.
- **No ORM, no DB** — data is fetched from BGG and cached in-process. There is no persistence layer.
- **IMemoryCache, not distributed cache** — game details cached 6h, collection 30min, hotness 30min. In-process is sufficient; this is a single-user desktop tool.
- **Lazy complexity fetch** — `recommend_to_play` only calls `/thing?stats=1` for weight data when `max_weight` is specified, because weight is not available from the collection endpoint.
- **202 polling** — BGG's `/collection` endpoint returns HTTP 202 on first hit. `BggClient` polls up to 12 times (~36s) before giving up. This is a BGG API quirk, not a bug.
- **SemaphoreSlim rate limit** — 1-second minimum between outgoing requests, enforced in `BggClient`. BGG will throttle or ban aggressive clients.
- **Tool errors as strings** — tools return descriptive error messages rather than throwing, so Claude Desktop gets a readable response instead of an unhandled exception.
- **Tool discovery via reflection** — `AddToolsFromAssembly` scans the assembly; no manual tool registration needed.
- **Build before restart** — must run `dotnet build -c Release` after any code change before restarting Claude Desktop. The `--no-build` flag is set in the Claude Desktop config to prevent dotnet's "Building..." output from corrupting the JSON-RPC stream.

## Coding Conventions
- Naming:         PascalCase for types and methods, camelCase for locals/parameters, standard C# conventions
- Models:         immutable `record` types — do not convert to classes
- Async:          all network operations are `async Task<T>` with `CancellationToken` threading through
- Error handling: try/catch in tool methods; return error description string, do not rethrow to MCP host
- Comments:       explain non-obvious BGG API quirks inline (e.g., 202 polling behavior, weight-fetch laziness)
- Namespaces:     `AgenticAIBGGBrowser.Bgg` for API concerns, `AgenticAIBGGBrowser.Tools` for MCP tools

## Testing Expectations
No test project currently. If tests are added:
- Unit test `BggClient` caching and polling logic with mocked `HttpMessageHandler`
- Do not test tool wiring — that's covered by running against Claude Desktop

## Dependencies
```
ModelContextProtocol                  1.2.0   — MCP C# SDK (stdio transport, tool reflection)
Microsoft.Extensions.Hosting          10.0.7  — Generic host, DI, configuration
Microsoft.Extensions.Http             10.0.7  — IHttpClientFactory
Microsoft.Extensions.Caching.Memory  10.0.7  — IMemoryCache
System.Xml.Linq                       (BCL)   — XDocument/XElement XML parsing
```

## Off-Limits Areas
- Do not change the stdout/stderr logging redirection in `Program.cs` — corrupts MCP stream.
- Do not remove `--no-build` from the Claude Desktop config args.
- Do not switch from stdio transport without discussing first — it is required by Claude Desktop's MCP integration.

## Claude Desktop Config
Windows Store / MSIX install path (not the standard `%APPDATA%\Claude\`):
```
C:\Users\justi\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude_desktop_config.json
```

## Current Focus
Core functionality is complete and working. The six tools are stable. No active feature work in progress.

## Known Issues / Tech Debt
- No test project — all validation is manual via Claude Desktop.
- `BggDiagnosticTools.cs` is a debug helper and not intended for end-user use; consider gating it behind a config flag if the project grows.
- Game weight fetch in `recommend_to_play` makes one HTTP call per game when `max_weight` is set — could be slow for large collections with no cached entries.
