# Deploy Dungeon Escape

## Local Docker Compose

Install Docker Engine and the Docker Compose plugin, then run from the repository root.

```bash
docker compose up -d --build --wait
curl --fail --show-error http://127.0.0.1:8080/health
docker compose ps
```

Open [the game](http://127.0.0.1:8080). Choose a different host port with `DUNGEON_PORT=8081 docker compose up -d --wait`. Keep the same environment settings and Compose project name when running later commands. To remove the container and network while retaining the database, use `docker compose down`. SQLite writes the database and its WAL and SHM sidecars to the named volume `<project>_dungeon-data`, mounted at `/data`.


## Public Docker host or virtual server

1. Build from the approved release checkout with `docker build --pull -t dungeon-escape:1.0.0 .`. A VM can use the included Compose file. On a managed Docker platform, deploy that image or let the provider build it from the repository root.
2. Run **one replica**. Give it a local persistent disk mounted read-write at `/data`. On hosts that provision an existing directory, set it to UID and GID `1654:1654` with mode `0700` before startup. The service must be able to create and modify all SQLite sidecars. Use a disk that supports SQLite WAL locking with the API on the same machine. Compose initializes a new Docker named volume from the image with the correct permissions. Reuse the same volume or disk when replacing the service. [Docker volume behavior](https://docs.docker.com/engine/storage/volumes/).
3. Point the public hostname at a TLS-terminating reverse proxy. Install a valid certificate, configure renewal, redirect HTTP to HTTPS, and restrict the backend port to the proxy. The included Compose configuration publishes the port on loopback for a proxy on the same host. For a proxy on a private container network, route to port 8080 on that network and keep the backend unreachable from the public internet.
4. Configure the health probe to issue `GET /health` on the internal HTTP port. Migrations and WAL setup finish before the API serves requests. `/health` is a liveness endpoint and performs no database query after startup. Use a stop timeout of at least 35 seconds when supported. Run a smoke test over the public HTTPS hostname after deploying.

### Environment variables

| Setting | Default and use |
| --- | --- |
| `DUNGEON_PORT` | Compose host port, default `8080` |
| `DUNGEON_BIND_ADDRESS` | Compose host bind address, default `127.0.0.1` |
| `DUNGEON_IMAGE` | Compose image tag, default `dungeon-escape:local` |
| `DUNGEON_KNOWN_PROXY` | Compose value for `ReverseProxy__KnownProxy` |
| `DUNGEON_OPENAPI_ENABLED` | Compose value for `OpenApi__Enabled`, default `false` |
| `ASPNETCORE_ENVIRONMENT` | `Production` in the image and Compose |
| `ASPNETCORE_HTTP_PORTS` | `8080` inside the image. For a different internal port on a managed platform, update routing and probes to match. Compose expects port 8080 inside the container. |
| `ConnectionStrings__DungeonEscape` | `Data Source=/data/dungeon-escape.sqlite;Default Timeout=5`. Keep the SQLite file on the mounted disk. |
| `ReverseProxy__KnownProxy` | Exact IP of the immediate trusted TCP peer as seen by Kestrel. Leave empty for direct local HTTP. |
| `OpenApi__Enabled` | Disabled by default in Production. Keep the public route off because local development can generate the full contract. |
| `Sessions__MaximumSessions` | Active in-memory session gate limit, default `128` |
| `Sessions__IdleTimeout`, `Sessions__DurableRetention`, `Sessions__SweepInterval` | .NET time spans. Defaults are `00:30:00`, `7.00:00:00`, and `00:01:00`. |

For Compose, set the `DUNGEON_*` values in the shell or a local `.env` file. To change other runtime settings, add them under `services.api.environment` in a Compose override file.

For a trusted proxy, set `X-Forwarded-Proto` from the actual client-facing scheme and overwrite any incoming value. Set the trusted peer IP in app configuration. For a host proxy reaching a Docker-published loopback port this can be the bridge gateway address as seen by the container. Determine the actual peer on your host. The app accepts one scheme hop from the configured peer and HSTS applies to HTTPS outside Development. Leave the ASP.NET Core global forwarding switches (`ASPNETCORE_FORWARDEDHEADERS_ENABLED` and `DOTNET_FORWARDEDHEADERS_ENABLED`) unset. If the provider cannot supply a stable trusted peer, enforce HTTPS and HSTS at its edge and leave application forwarding disabled. [ASP.NET Core proxy configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).

### Capability privacy and traffic limits

URLs under `/api/games/{gameId}` contain bearer capabilities. Creation also returns a capability in the response body and `Location` header. In proxy access and error logs, tracing, request replay, analytics, and support tooling, omit raw paths and URLs, query strings, request and response bodies, `Location` headers, and other fields that may capture those values. Use route templates and status codes for observability. Disable collection for private API traffic at any boundary that cannot redact it, including failed requests and CDN or load-balancer logs. Respect `Cache-Control: no-store` and disable shared caching for the private API. Before exposing the host, create a throwaway session over HTTPS and check edge, service, and telemetry logs for the capability.

The API limits concurrent requests and game creation, constrains request bodies, and returns generic production errors. Rate limiting reduces abuse and provides limited protection against denial of service. Apply host-level traffic controls appropriate to your deployment.

## Backup, upgrade, and restore

Keep backups outside the Docker volume and restrict access. Snapshots, scores, and player display names are part of the database. For a simple offline backup, stop the only writer and copy the entire data directory. Keep any SQLite sidecars alongside the database.

```bash
backup_dir="$HOME/dungeon-escape-backups/$(date -u +%Y%m%dT%H%M%SZ)"
install -d -m 0700 "$backup_dir"
docker compose stop api
docker compose cp api:/data/. "$backup_dir/"
```

Restart the same instance with `docker compose start --wait api` after a routine backup. Retain the backup in protected storage.

For an upgrade, record the running image tag or ID and take a backup before applying new migrations. Keep the Compose project name and named volume constant. After selecting the approved release checkout, use the following commands while the old API is stopped. For a prebuilt image, set `DUNGEON_IMAGE` to its versioned tag and replace the build step with pulling or loading that image.

```bash
docker compose build --pull
docker compose up -d --no-build --wait
curl --fail --show-error http://127.0.0.1:8080/health
```

Confirm an existing save and a known leaderboard entry. For rollback after a schema change, pair the previous image with its pre-upgrade backup. Restore into a fresh volume so the upgraded copy remains available. For example, use a new Compose project on another loopback port with the previous image already present locally.

```bash
export DUNGEON_IMAGE=dungeon-escape:previous
export DUNGEON_PORT=8081
tar -C "$backup_dir" -cf - . |
  docker compose -p dungeon-escape-restore run --rm --no-deps -T --entrypoint tar api -xf - -C /data
docker compose -p dungeon-escape-restore up -d --no-build --wait
curl --fail --show-error http://127.0.0.1:8081/health
```

Use the restored instance as the sole backend after verifying it. For normal shutdown, replacement, and upgrades, retain the named volume. Keep the database off ephemeral storage.

## Container release smoke test

Use an isolated Compose project and leave its volume in place through the full test.

```bash
export DUNGEON_PORT=18086
docker compose -p dungeon-escape-smoke up -d --build --wait
curl --fail --show-error http://127.0.0.1:18086/health
docker compose -p dungeon-escape-smoke exec -T api sh -ec '
  test "$(id -u)" -ne 0
  test -w /data
  test -w /tmp
  test ! -w /app
  test -s /data/dungeon-escape.sqlite
  curl --fail --silent http://127.0.0.1:8080/health
  ls -la /data
'
docker diff "$(docker compose -p dungeon-escape-smoke ps -q api)"
```

Open [the smoke-test game](http://127.0.0.1:18086). Start an Easy procedural dungeon with seed `-317`, BFS, and the name **Explorer**. Move with `DDSSSS`, record the turn count and position, refresh, and choose **Continue game**. Repeat after `docker compose -p dungeon-escape-smoke restart api` and then after `docker compose -p dungeon-escape-smoke up -d --force-recreate --wait api`. Wait for health before restarting play each time. Open an independent browser profile and create another game to check that its movement leaves Explorer's saved state intact.

Finish Explorer's run with `DDDDWWDDSSSSSSAA`. Confirm the score and one matching leaderboard entry when filtered by Easy and `-317`. Rebuild and replace the container with `docker compose -p dungeon-escape-smoke up -d --build --force-recreate --wait api`. Check that the completed game and its single leaderboard entry persist. Use `docker compose -p dungeon-escape-smoke logs api` for diagnostics and `docker compose -p dungeon-escape-smoke down` to stop and retain the volume.
