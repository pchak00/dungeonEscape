# Architecture

```mermaid
flowchart LR
    Browser["Browser frontend"] --> API["ASP.NET Core REST API"]
    API --> Sessions["Session management"]
    Sessions --> Core["Core game engine"]
    Sessions --> Store["EF Core persistence"]
    API --> Store
    Store --> SQLite[("SQLite")]
    CLI["Standalone CLI"] --> Core
    CLI --> Save["JSON save"]
    Tests["Automated tests"] -.-> Core
    Tests -.-> API
```

## Game engine and algorithms

The browser and standalone CLI use the same C# game rules. The API owns browser game state and scoring. The CLI runs the engine directly and saves to local JSON.

Iterative depth-first search carves connected corridors with an explicit stack. The seed and generator settings determine terrain and placement. Guards select their movement through Hunter, Sentinel, and Wraith strategies. BFS and A* share a pathfinder interface and return shortest paths on the orthogonal, uniform-cost grid. A* prioritizes nodes using Manhattan distance.

## Concurrency and persistence

EF Core stores the session revision and full JSON game state in SQLite. A per-session gate sequences operations in one API process. The write still checks the expected revision in the database so a stale request cannot overwrite newer progress. One transaction saves an escaped game's final snapshot and its unique completed-run record. Relational run columns support ranking and filtering without loading snapshots.

The game capability grants access to a session and its private history. SQLite stores a SHA-256 hash of the capability. The API limits request bodies to 8 KiB, admits up to 64 concurrent API requests, and shares a game creation quota of 16 requests per minute. Private responses disable caching. The browser uses a same-origin content security policy, and production diagnostics omit raw capability URLs.

See the [API guide](api.md) for routes, scoring, and database details, and the [deployment guide](deployment.md) for HTTPS, log handling, and backups.
