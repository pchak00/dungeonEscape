# Dungeon Escape

Dungeon Escape is a turn-based dungeon game for the browser and terminal. Play a predefined dungeon or replay a procedural seed, then compare your escape score on the leaderboard. Both clients share the same C# game engine.

[![CI](https://github.com/pchak00/dungeonEscape/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/pchak00/dungeonEscape/actions/workflows/ci.yml)
![C# · .NET 10 · ASP.NET Core · SQLite · Docker](docs/badges/stack.svg)

[![148 passing tests · 95.10% Core line coverage · 88.58% API line coverage](docs/badges/verification.svg)](https://github.com/pchak00/dungeonEscape/actions/runs/50357730547)

Test count and line coverage are static measurements from the linked CI run. The CI badge follows `main`.

![Browser gameplay showing the dungeon map, guards, inventory, and movement controls](docs/screenshots/gameplay.png)

## Quick start

With Docker Engine and the Docker Compose plugin, run from the repository root.

```bash
docker compose up -d --build --wait
```

Open the game locally at [127.0.0.1:8080](http://127.0.0.1:8080). Try **Procedural dungeon**, **Easy**, seed **-317**, and **BFS**. Move with **WASD**, the arrow keys, or the on-screen controls. See the [gameplay guide](docs/gameplay.md).

With the .NET 10 SDK, run either client or collect coverage locally.

```bash
dotnet run --project src/DungeonEscape.Api -- --urls http://localhost:5178
dotnet run --project src/DungeonEscape.Cli
dotnet test DungeonEscape.slnx -c Release --collect "XPlat Code Coverage" --results-directory artifacts/test-results
```

The API command serves the browser game at [localhost:5178](http://localhost:5178). The CLI stores local progress in `game.json`.

## Architecture and engineering

- **Shared engine.** The ASP.NET Core Minimal API and standalone CLI use the same C# rules. The browser frontend uses HTML, CSS, and JavaScript. The API owns browser game state and scoring.
- **Generation and enemy behavior.** Iterative depth-first search carves connected corridors. Seeded placement makes layouts reproducible with matching generator settings. Easy, Normal, and Hard presets configure Hunters, Sentinels, and Wraiths.
- **REST API and concurrency.** The API exposes dungeon selection, movement, power-ups, private run history, and leaderboard queries. Per-session gates sequence browser operations, and optimistic revision checks reject stale writes.
- **Durable persistence.** EF Core writes session snapshots and run records to SQLite. One transaction saves the final snapshot and its unique completed run. The browser can resume an active session after refresh or restart.
- **Security and verification.** The API hashes session capabilities in storage, limits request bodies and traffic, and sets security headers and private-cache controls. GitHub Actions runs the Release build, xUnit suites, formatting, NuGet audit, migration checks, and a Docker health test.

[Architecture](docs/architecture.md) · [REST API and persistence](docs/api.md) · [CI workflow](.github/workflows/ci.yml)

## Pathfinding benchmarks

BFS and A* share a pathfinder interface. Both find shortest routes on the orthogonal, uniform-cost grid. A* uses Manhattan distance as its heuristic.

| Grid | BFS mean nodes | A* mean nodes | BFS µs | A* µs |
| --- | ---: | ---: | ---: | ---: |
| 11 × 11 | 35.8 | 23.9 | 3.47 | 3.43 |
| 21 × 21 | 140.1 | 90.4 | 14.51 | 15.21 |
| 31 × 31 | 281.9 | 186.4 | 30.74 | 35.57 |
| 99 × 99 | 3,677.9 | 2,198.2 | 489.02 | 548.75 |

BFS and A* found equally short paths on all 36 queries. A* explored fewer nodes at every grid size, and BFS was faster on the three larger grids in this run. [Benchmark methodology and reproduction command](docs/benchmarks.md).

## Deployment limits

Run a single API instance with local SQLite and persistent storage mounted at `/data`. Public hosting requires HTTPS and careful handling of session capability URLs in logs. Saved sessions expire after seven days of inactivity by default. Replaying a seed requires compatible generator logic and settings. See the [deployment and database recovery guide](docs/deployment.md).

[Main menu](docs/screenshots/menu.png) · [Escape score](docs/screenshots/completion.png) · [Leaderboard](docs/screenshots/leaderboard.png)

## Provenance

Dungeon Escape grew out of a collaborative coursework game originally written in Java. The predefined layouts and legacy save fixture preserve compatibility with that version. See [RECONSTRUCTION.md](RECONSTRUCTION.md) for development history and attribution. The project currently has no repository-level software license.
