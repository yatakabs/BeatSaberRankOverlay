# BeatSaberRankOverlay – AI coding agent notes

## Big picture

Hosted Blazor WebAssembly app: **Client (WASM)** renders the overlay and calls **Server (ASP.NET Core)** APIs; Server talks to **ScoreSaber** + persists player/snapshot data to local blob storage.

- Core/domain code: `src/Common/Core/src/`
- Web app: `src/Web/BlazorWasm/{Client,Server,Shared}/`

## Data flow you’ll touch most

- Overlay UI is `src/Web/BlazorWasm/Client/Pages/Overlay.razor(.cs)`.
- Client fetches snapshot → then periodically fetches profile + recent scores (see `src/Web/BlazorWasm/Client/Pages/OverlayViewModel.cs`).
- Images are proxied via Server: client rewrites remote URLs to `/api/images/{escapedUrl}`.

Server endpoints used by the overlay (see `src/Web/BlazorWasm/Server/Controllers/`):

- `GET /api/players/{playerId}/platforms/{platformId}/snapshots/{snapshotId}` (snapshots)
- `GET /api/players/{playerId}/platforms/{platformId}/profile` (rank-platform profile)
- `GET /api/players/{playerId}/platforms/{platformId}/scores/recent/ranked?since=...&count=...` (recent ranked scores; `MaxRecentScores=30`)
- `GET /api/images/{url}` (image proxy)
- If no snapshot is provided, client falls back via `GET /api/configurations/players/{playerId}`.

## Project-specific conventions

- `.editorconfig` enforces `this.` qualification for instance members (treat as non-negotiable).
- Strongly-typed IDs via UnitGenerator: `PlayerId` (`PlayerId.New()` generates ULID) and `RankPlatformId` (`RankPlatformId.WellKnownPlatforms.*`). Files: `src/Common/Core/src/PlayerId.cs`, `src/Common/Core/src/RankPlatformId.cs`.
- Client MVVM is reactive:
	- ViewModels often use `ReactivePropertySlim<T>`/`ReactiveCollection<T>`.
	- UI uses custom components `BindingView<T>` / `AutoBindingView<T>` that re-render on `INotifyStateChanged`.

## Storage + external integrations

- Server registers ScoreSaber HTTP client (`ScoreSaberApiClient.HttpClientName`) with base address `https://scoresaber.com/` in `src/Web/BlazorWasm/Server/Program.cs`.
- Local persistence uses `Storage.Net` directory blobs; default data dir is `Server/.database` (config section `Storage:Blob`).
- Snapshots are polymorphic JSON (base `PlayerScoreSnapshot` → concrete `ScoreSaberPlayerSnapshot`) configured in `Server/Program.cs`.

## Developer workflows

- Build: `dotnet build RankOverlay.sln`
- Run hosted app: `dotnet run --project src/Web/BlazorWasm/Server/RankOverlay.Web.BlazorWasm.Server.csproj`
- Tests (currently minimal): `dotnet test src/Common/Core/test/RankOverlay.Core.Tests.csproj`
- Debugging: in Development, Server enables WebAssembly debugging (`app.UseWebAssemblyDebugging()` in `Server/Program.cs`).
