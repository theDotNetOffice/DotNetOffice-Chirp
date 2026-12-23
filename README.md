# DotNetOffice Chirp

A small Twitter-style app (**ASP.NET Core 9 + Angular 19 + PostgreSQL + Redis**) built to learn caching **by watching it work**.
It starts with **no cache**, breaks under load, and then gets fixed step by step with every technique from the
*Caching: Zero to Interview* series by **The DotNet Office**.

> DotNetOffice Chirp is a demo project for learning. It is not affiliated with Twitter/X.

## What you need

- **Docker Desktop** (Windows: turn on WSL 2 when asked) — everything else runs inside Docker
- **VS Code** (or Visual Studio) — only to read the code

No .NET SDK, Node.js, PostgreSQL or Redis install needed.

## Start

```powershell
git clone https://github.com/theDotNetOffice/DotNetOffice-Chirp.git
cd DotNetOffice-Chirp
.\scripts\run-step.ps1 0
```

The first start takes a few minutes (it builds the images and seeds **20,000 users, ~1.7 M follows and 200,000 posts**).
Then open:

| URL | What |
|---|---|
| http://localhost:8080 | the app |
| http://localhost:8080/dashboard | live **Cache Dashboard** (requests/s, DB queries/s, hit ratio, p99, errors, 429s, Redis memory) |

macOS / Linux: use `./scripts/run-step.sh 0` and `./scripts/load-test.sh feed`.

## The 13 steps (0 to 12)

One codebase. `CHIRP_STEP` (set by `run-step.ps1`) switches each technique on, and every technique lives in its own file.

| Step | Technique | Open this file | Load test | Series part |
|---|---|---|---|---|
| 0 | No cache: watch it break | `Caching/NoCacheStrategy.cs`, `Services/Sql.cs` | `feed` | 1 |
| 1 | Memory cache (cache-aside) | `Caching/MemoryCacheStrategy.cs` | `feed` + Profile page "read 10 times" | 2, 4 |
| 2 | Redis distributed cache | `Caching/RedisCacheStrategy.cs` | `feed`, `trending` | 3, 8 |
| 3 | HybridCache (L1 + L2) | `Caching/HybridCacheStrategy.cs` | `feed`, `trending` | 22 |
| 4 | Eviction + warming | `Services/StartupJobs.cs`, `docker-compose.yml` (maxmemory) | `avalanche` | 10, 12 |
| 5 | Hot key, breakdown, stampede | `Services/TrendingService.cs`, `Caching/RedisLock.cs` | `trending` | 13, 14, 15 |
| 6 | Thundering herd | `Program.cs` (rate limiter), `loadtest/herd.js` | `herd` (fixed vs `RETRY=jitter`) | 16 |
| 7 | Avalanche: TTL jitter | `Caching/TtlJitter.cs` | `avalanche` | 17 |
| 8 | Penetration: null caching + Bloom filter | `Services/PostService.cs`, `Caching/BloomFilter.cs` | `penetration` | 18 |
| 9 | Fan-in (batching) + fan-out (parallel, timeout) | `Services/FeedService.cs`, `Services/HomeService.cs` | `home` | 19, 20 |
| 10 | Fan-out on write vs read (timeline) | `Services/TimelineService.cs` | `timeline` | 21 |
| 11 | Production: Redis down | `Caching/SafeDistributedCache.cs`, `Caching/RedisCircuit.cs` | `mixed` + `scripts/redis-down.ps1` | 23 |
| 12 | Bonus: edge cache, write-behind, our own LRU | `web/nginx.conf`, `Services/LikeService.cs`, `Caching/LruCache.cs` | `edge`, `likes`, `lru` | 2, 5, 6, 7, 11, 22 |

Run a load test while the dashboard is open:

```powershell
.\scripts\load-test.ps1 feed
.\scripts\load-test.ps1 herd -Env RETRY=jitter
.\scripts\load-test.ps1 penetration -Env FAKE=repeat
```

Other helpers: `reset.ps1` (empty every cache), `redis-down.ps1` / `redis-up.ps1`, `stop.ps1`.

## Why the database is "slow"

Real databases live on another machine. To feel like that on one laptop, every query waits **25 ms**
(`DB_LATENCY_MS`) while holding a connection, and the pool has only **20 connections** per API server (`DB_POOL_SIZE`).
Both are in `.env`, so you can change them. Everything else (the queries, the data, the caches) is real.

## Architecture

```
Angular (nginx :8080) ──/api──▶ api1 ┐
                     (round robin)   ├─▶ PostgreSQL (20k users, 200k posts)
                              api2 ──┘   Redis (64 MB, allkeys-lru)
```

Every API response carries `X-Cache: HIT|MISS|NONE`, `X-Served-By: api1|api2` and `X-Elapsed-Ms`, and the app shows them on screen.

© 2026 The DotNet Office · YouTube: The DotNet Office · dotnetoffice.com
