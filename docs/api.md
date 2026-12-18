# API and persistence

Start the API locally with `ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/DungeonEscape.Api -- --urls http://localhost:5178` to view the generated [OpenAPI contract](http://localhost:5178/openapi/v1.json). Production leaves the OpenAPI route disabled by default. The contract is generated from endpoint definitions and DTOs. A private development instance can also set `OpenApi__Enabled=true`.

## Endpoints

| Method and route | Request or result |
| --- | --- |
| `GET /health` | Application health |
| `GET /api/dungeons` | Predefined dungeon IDs, modes, classic dimension bounds, and pathfinding algorithms |
| `GET /api/difficulties` | Preset sizes, lives, key requirements, enemy mix, and power-up counts |
| `POST /api/games` | `playerName`, `dungeon`, optional `pathfinding`. Returns **201**, a `Location` header, and the initial snapshot. |
| `GET /api/games/{gameId}` | Current snapshot with the run ID, turn and capture counts, final score after escape, and events from the latest accepted action |
| `POST /api/games/{gameId}/move` | `direction` and `expectedRevision` |
| `POST /api/games/{gameId}/powerups` | `type`, `expectedRevision`, and either `guardId` or zero-based `target: { row, column }` |
| `POST /api/games/{gameId}/restart` | `expectedRevision`. Restores the original layout and starting lives. Clears collected keys and inventory. |
| `POST /api/games/{gameId}/next-dungeon` | `expectedRevision` and `dungeon`. Available after escape. |
| `DELETE /api/games/{gameId}?expectedRevision=0` | Removes the saved session using its current revision. Returns **204**. |
| `GET /api/games/{gameId}/history` | Private completed runs, newest first. Optional `limit` (default 20, maximum 100) and `offset` (default 0). |
| `GET /api/leaderboard` | Official procedural runs by default. Optional `difficulty`, `seed`, `mode`, `dungeonId`, and `limit` (default 20, maximum 100). |

Create a procedural game with a fixed seed.

```bash
curl --fail-with-body http://localhost:5178/api/games \
  -H 'Content-Type: application/json' \
  -d '{"playerName":"Explorer","dungeon":{"mode":"procedural","difficulty":"easy","seed":-317},"pathfinding":"aStar"}'
```

A `dungeon` uses `mode: "predefined"` with `dungeonId` (1 or 2), `mode: "procedural"` with `difficulty` (`easy`, `normal`, or `hard`) and optional `seed`, or `mode: "classic"` with `rows`, `columns`, and optional `seed`. Classic dimensions range from 9 to 49 per axis. Pathfinding accepts `bfs` (default) or `aStar`. Movement accepts `up`, `down`, `left`, and `right`. Stored power-up types are `stunGuard` and `removeWall`. Use the guard ID in the current snapshot.

Successful reads and gameplay actions return **200**. Invalid input and rejected moves return **400**, missing or expired sessions return **404**, and stale revisions or incompatible game actions return **409**. Rate limits return **429**, oversized bodies return **413**, and capacity exhaustion or database failures return **503**. An unsupported or unreadable snapshot returns **409** with `snapshot-unavailable` and retains the saved data. Errors use Problem Details, with application codes such as `stale-revision`. On a stale revision, fetch the latest snapshot before deciding whether to send another action.

## Sessions and persistence

A 256-bit capability authorizes access to a saved game and its private history. SQLite stores the SHA-256 hash of the capability. The browser stores only the capability in localStorage, and game responses use `Cache-Control: no-store`. The application suppresses routine framework request logs that include raw paths. Apply the capability handling rules in the [deployment guide](deployment.md) at every proxy and telemetry layer.

- A short-lived EF Core context loads the committed snapshot for each request. Per-session asynchronous gates serialize operations within one API process. Requests for different games can progress independently.
- The revision starts at zero. An accepted move or stored power-up increments the revision and the current run's turn count. Rejected actions update neither. A manual restart, final-life capture, or dungeon progression begins a new run with a new identifier and zero turns and captures. A final-life capture still increments the session revision. Other captures retain the current run and increment its capture count.
- EF Core includes the original revision in the update or delete predicate. On escape, the transaction updates the revision and snapshot, inserts the unique completed run, and commits both together. If the insert fails, SQLite rolls back the snapshot as well. A failed or uncertain write discards the request-local engine. The next request loads from SQLite.
- By default, the process holds up to 128 active session gates. After 30 idle minutes a gate can be evicted to admit another game. The saved game remains resumable for seven days of inactivity. Accepted actions, game reads, and history reads refresh that deadline. Expired sessions return **404**, and the one-minute sweep removes their snapshots. Completed runs survive session expiry and deletion.
- Configure `Sessions:MaximumSessions`, `Sessions:IdleTimeout`, `Sessions:DurableRetention`, and `Sessions:SweepInterval` through ASP.NET Core configuration. The supported deployment is one API instance with a local SQLite file. The CLI continues to use its independent `game.json` and legacy save parser.

### SQLite schema and migrations

The web app uses EF Core 10 with SQLite. When using the local SDK run command, the default database is `src/DungeonEscape.Api/dungeon-escape.sqlite`. Set `ConnectionStrings:DungeonEscape` (environment variable `ConnectionStrings__DungeonEscape`) to choose another file. For example:

```bash
export ConnectionStrings__DungeonEscape="Data Source=$PWD/dungeon-escape.sqlite;Default Timeout=5"
dotnet run --project src/DungeonEscape.Api -- --urls http://localhost:5178
```

Startup applies committed migrations before accepting requests, then enables write-ahead logging. This keeps initialization simple for a local single-instance app. Migration errors stop startup. To apply the same migrations explicitly:

```bash
dotnet tool restore
dotnet ef database update --project src/DungeonEscape.Api
```

| Table | Storage and indexes |
| --- | --- |
| `GameSessions` | Internal UUID, unique capability hash, versioned JSON snapshot, revision, status, UTC creation/access/update times, run ID, dungeon metadata, turn/capture counts, final score, and latest events. Indexed by hash and last access. |
| `CompletedRuns` | One row per unique run ID. Records the internal session ID, player, dungeon and generation configuration, difficulty, seed, pathfinder, scoring version, key/life/turn/capture totals, score, eligibility, and UTC completion. Indexed for private history, leaderboard filtering, and ranking. |

The JSON snapshot is a cohesive aggregate. Keys refer to sets, guards carry behavior state, inventories have their own order, and terrain can change mid-game. Persisting them together reuses the CLI snapshot mapping and restores the dungeon in one operation. Completed runs use relational columns so SQLite can filter and rank them without reading game snapshots. Their internal session ID groups history without a cascading relationship to the expiring snapshot.

## Scoring and ranking

A successful run starts with **1,000 points**. Add **100** per collected key and **200** per remaining life. Subtract **5** per valid move or stored power-up turn and **150** per capture. Clamp the base score to zero, then apply the difficulty multiplier and round to the nearest whole point, with halves rounded up.

| Category | Multiplier |
| --- | ---: |
| Easy | 1.0 |
| Normal | 1.5 |
| Hard | 2.0 |
| Predefined or classic custom | 1.0 |

Only escapes from an official procedural preset qualify for the default leaderboard. Predefined and classic custom escapes appear in private history and can be queried separately with `?mode=predefined&dungeonId=1` or `?mode=classic`. Results sort by score descending, then turns ascending, completion time ascending, and run ID ascending. Rank is the position within the filtered results. For example, `GET /api/leaderboard?difficulty=easy&seed=-317&limit=20` compares runs on one layout. Different seeds can produce different difficulty within the same preset. Ranking is for this anonymous prototype, where player display names are self-selected and duplicate names are allowed.

