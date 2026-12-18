# Dungeon Escape

Dungeon Escape is a turn-based strategy game for the browser and terminal. Collect keys, evade guards, and escape a procedurally generated dungeon. Choose a predefined dungeon or replay a procedural seed, and compare completed runs on the leaderboard.

![Dungeon Escape gameplay showing the maze, guards, inventory, and movement controls](docs/screenshots/gameplay.png)

**Stack** · C# and .NET 10 · ASP.NET Core Minimal APIs · EF Core and SQLite · HTML, CSS, and JavaScript · xUnit · Docker Compose · GitHub Actions

## Getting started

Run from the repository root with Docker Engine and the Docker Compose plugin.

```bash
docker compose up -d --build --wait
```

Open [Dungeon Escape](http://127.0.0.1:8080). Try **Procedural dungeon**, **Easy**, seed **-317**, and **BFS**. Move with **WASD**, the arrow keys, or the on-screen controls. The [gameplay guide](docs/gameplay.md) explains power-ups and the difficulty presets.

With the .NET 10 SDK installed, run the API, CLI, or tests directly.

```bash
dotnet run --project src/DungeonEscape.Api -- --urls http://localhost:5178
dotnet run --project src/DungeonEscape.Cli
dotnet test DungeonEscape.slnx -c Release
```

The first command serves the browser game at [localhost:5178](http://localhost:5178). The CLI saves independent progress in `game.json` in the launch directory.

## Features

- Reproducible seeded generation with Easy, Normal, and Hard presets.
- Hunter, Sentinel, and Wraith strategies with interchangeable BFS and A* navigation.
- Isolated browser sessions with revision checks and transactional SQLite saves. Continue after a page refresh or service restart while the session is active.
- Server-authoritative scoring, a persistent leaderboard, and private run history.

## Architecture

The browser uses an ASP.NET Core REST API for dungeon selection, gameplay, private history, and leaderboard queries. Both the API and the CLI share the C# engine. Iterative depth-first search generates connected layouts, and guards navigate using BFS or A* with Manhattan distance. SQLite and EF Core persist browser progress with optimistic revision checks and atomic completion records. Session capabilities, request limits, and browser security headers protect the API.

[Architecture](docs/architecture.md) · [REST endpoints and persistence](docs/api.md)

## Benchmark results

These are the recorded Release measurements over nine queries per grid size. Time is the median sample's mean time per search.

| Grid | BFS mean nodes | A* mean nodes | BFS µs | A* µs |
| --- | ---: | ---: | ---: | ---: |
| 11 × 11 | 35.8 | 23.9 | 3.47 | 3.43 |
| 21 × 21 | 140.1 | 90.4 | 14.51 | 15.21 |
| 31 × 31 | 281.9 | 186.4 | 30.74 | 35.57 |
| 99 × 99 | 3,677.9 | 2,198.2 | 489.02 | 548.75 |

Both algorithms found equally short paths on all 36 queries. A* explored fewer nodes at every size. BFS was faster on the three larger grids in this run. [Benchmark methodology and reproduction command](docs/benchmarks.md).

## Testing

| Suite | Passing tests | Line coverage | Branch coverage |
| --- | ---: | ---: | ---: |
| Core | 94 | 95.10% | 84.10% |
| API integration | 54 | 88.58% | 68.60% |

```bash
dotnet test DungeonEscape.slnx -c Release --collect "XPlat Code Coverage" --results-directory artifacts/test-results
```

The [CI workflow](.github/workflows/ci.yml) checks the Release build, tests and coverage, formatting, NuGet advisories, EF migration consistency, Docker image construction, and container startup and health.

## Deployment and limitations

- Run a single API instance with local SQLite. Mount a persistent volume at `/data` to retain sessions and leaderboard entries across container replacements.
- Public deployments require HTTPS. The browser holds an anonymous capability that grants access to the session. Keep capability URLs out of proxy, access, and telemetry logs.
- Saved sessions expire after seven days of inactivity by default. Completed runs remain available to the leaderboard after a session expires.
- Seeds vary in difficulty within a preset. Replaying a seed requires compatible generation logic and settings, so an updated generator may produce a different layout.

See the [deployment guide](docs/deployment.md) for configuration, backups, upgrades, and verification.

[Main menu](docs/screenshots/menu.png) · [Escape score](docs/screenshots/completion.png) · [Leaderboard](docs/screenshots/leaderboard.png)

## Provenance

Dungeon Escape grew out of a collaborative coursework game originally written in Java. The predefined layouts and legacy save fixture preserve compatibility with that version. The project currently has no repository-level software license. Redistribution is subject to clearance of the code, layouts, rules, tests, and assets, including contributions from other authors.
