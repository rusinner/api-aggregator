# API Aggregator

[![CI](https://github.com/rusinner/api-aggregator/actions/workflows/ci.yml/badge.svg)](https://github.com/rusinner/api-aggregator/actions/workflows/ci.yml)

An ASP.NET Core (.NET 10) Web API that queries three external APIs in parallel and returns
their results as one list that can be filtered and sorted. The sources are
**OpenWeatherMap** (current weather), **NewsAPI** (articles) and **GitHub** (repository
search). If one source fails or is slow, the others still return; the failed source falls
back to its last successful result when one is cached. A second endpoint reports per-API
request statistics.

## Contents

- [Features](#features)
- [Quick start](#quick-start)
- [API keys](#api-keys)
- [Endpoints](#endpoints)
- [Architecture](#architecture)
- [Configuration](#configuration)
- [Tests](#tests)
- [Adding a new API](#adding-a-new-api)
- [Design decisions](#design-decisions)
- [Known limitations](#known-limitations)

## Features

| Assignment requirement | Where it is implemented |
| --- | --- |
| ASP.NET Core aggregation service | `src/ApiAggregator.Api`, controllers + Swagger |
| Architecture that makes new APIs easy to add | One `IExternalApiClient` class and one registration line per API ([steps](#adding-a-new-api)) |
| At least three external APIs, called at the same time | OpenWeatherMap, NewsAPI, GitHub; all calls start together (`Task.WhenAll`) |
| Endpoint for the aggregated data | `GET /api/aggregate` |
| Filtering and sorting | `category`, `from`, `to`; `sortBy=date\|title\|source\|relevance`, `order=asc\|desc` |
| Error handling, transient failures, fallback | Retry with exponential backoff and jitter, timeouts, circuit breaker; a failing source returns its last successful result (`stale`) or is reported as `failed`, never as a 500 |
| Unit tests | 176 xUnit tests, no network or keys needed |
| Documentation | This file and Swagger UI |
| Caching | Per-source in-memory cache with a fresh TTL and a longer stale TTL |
| Parallelism | All sources are requested at the same time; response time is that of the slowest source |
| Request statistics, in memory, thread-safe | `GET /api/stats`: totals, average time, fast/average/slow buckets per API |
| *Optional:* JWT bearer authentication | `POST /api/auth/token`; `/api/aggregate` and `/api/stats` require a token |
| *Optional:* background anomaly detection | Hosted service that logs a warning when an API's 5-minute average is over 50% above its overall average |

## Quick start

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
git clone https://github.com/rusinner/api-aggregator.git
cd api-aggregator
dotnet run --project src/ApiAggregator.Api
```

The app listens on `http://localhost:5169`, and Swagger UI opens at
`http://localhost:5169/swagger`. No setup is required: Development includes a demo account
and generates a JWT signing key at startup.

1. In Swagger, open **POST /api/auth/token** → *Try it out* and send:
   ```json
   { "username": "demo", "password": "demo-password" }
   ```
2. Copy `accessToken` from the response, click **Authorize** (top right), paste the token
   and confirm.
3. Open **GET /api/aggregate**, set `query` to `dotnet` and `city` to `Athens`, and execute.

Without API keys, OpenWeatherMap and NewsAPI appear as `skipped`. GitHub needs no key, so
it still returns results:

```json
"sources": [
  { "source": "OpenWeatherMap", "outcome": "skipped", "itemCount": 0, "durationMs": 0, "message": "API key is not configured.", "cachedAt": null },
  { "source": "NewsAPI", "outcome": "skipped", "itemCount": 0, "durationMs": 0, "message": "API key is not configured.", "cachedAt": null },
  { "source": "GitHub", "outcome": "success", "itemCount": 20, "durationMs": 1337, "message": null, "cachedAt": null }
]
```

The same steps from a terminal (in Windows PowerShell 5.1, type `curl.exe` instead of `curl`):

```bash
curl -X POST http://localhost:5169/api/auth/token \
  -H "Content-Type: application/json" \
  -d '{"username":"demo","password":"demo-password"}'

curl "http://localhost:5169/api/aggregate?query=dotnet&city=Athens" \
  -H "Authorization: Bearer <accessToken>"
```

## API keys

Keys are stored with [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets),
never in a committed file. Each one is optional; a source without its key is reported as
`skipped`.

| Key | Needed for | How to get it |
| --- | --- | --- |
| `OpenWeatherMap:ApiKey` | Weather (`city`) | Create a free account at [openweathermap.org](https://home.openweathermap.org/users/sign_up); the key is under *API keys*. **A new key can take up to 2 hours to activate**; until then the source reports `failed`. |
| `NewsApi:ApiKey` | News (`query`) | Register at [newsapi.org](https://newsapi.org/register). The free Developer plan allows 100 requests per day and is for development use only. |
| `GitHub:Token` | Optional | GitHub search works anonymously. A personal access token only raises the rate limit. |

Run these from the repository root:

```bash
dotnet user-secrets set "OpenWeatherMap:ApiKey" "<your-key>" --project src/ApiAggregator.Api
dotnet user-secrets set "NewsApi:ApiKey" "<your-key>" --project src/ApiAggregator.Api
dotnet user-secrets set "GitHub:Token" "<your-token>" --project src/ApiAggregator.Api
```

Restart the app after setting them. Environment variables work too (for example
`NewsApi__ApiKey`). The keys never appear in logs or error messages: the HTTP client log
redacts query strings, and client exceptions never include the request URL.

## Endpoints

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| POST | `/api/auth/token` | Anonymous | Exchange the demo credentials for a JWT |
| GET | `/api/aggregate` | Bearer token | Aggregated, filtered and sorted items from all sources |
| GET | `/api/stats` | Bearer token | Request statistics per external API |
| GET | `/health` | Anonymous | Liveness check, returns `Healthy` |

Errors are returned as [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457) JSON with a
`traceId`. Unhandled exceptions return a generic 500 with no internal details; the
full exception is only logged.

### POST /api/auth/token

Request body:

```json
{ "username": "demo", "password": "demo-password" }
```

`200 OK`:

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "tokenType": "Bearer",
  "expiresAt": "2026-12-11T11:55:29.3978549+00:00"
}
```

Send the token as `Authorization: Bearer <accessToken>`. It is valid for one hour
(`Jwt:TokenLifetime`). In Development the signing key is regenerated on every start, so
restarting the app invalidates existing tokens.

| Status | When |
| --- | --- |
| 400 | `username` or `password` missing (`errors` lists the fields) |
| 401 | Wrong credentials. The message is the same whichever field is wrong: `"title": "Invalid username or password."` |

### GET /api/aggregate

| Parameter | Type | Default | Description |
| --- | --- | --- | --- |
| `query` | string, ≤ 200 | | Search text for NewsAPI (matched in article titles and descriptions) and GitHub. At least one of `query` or `city` is required. |
| `city` | string, ≤ 100 | | City for the current weather (OpenWeatherMap). |
| `category` | string, ≤ 50 | | Keep only items of this category: `weather`, `news` or `repository` (case-insensitive). |
| `from` | ISO 8601 date or date-time | | Keep items dated at or after this instant. |
| `to` | ISO 8601 date or date-time | | Keep items dated at or before this instant. A date without a time (`2026-01-31`) includes that whole day. |
| `sortBy` | `date` \| `title` \| `source` \| `relevance` | `date` | `relevance` counts the search terms found in each item: a match in the title scores 2, a match in the description 1. |
| `order` | `asc` \| `desc` | `desc` | Sort direction. Ties are broken by title. |

Dates without an offset are read as UTC. When `from` or `to` is set, items without a date are
excluded. With `sortBy=date`, undated items are always placed last.

Each source runs only when it has what it needs; otherwise it is `skipped` with a reason:
OpenWeatherMap needs `city`, NewsAPI and GitHub need `query`, and OpenWeatherMap and NewsAPI
also need an API key.

Example: `GET /api/aggregate?query=dotnet&city=Athens`. The response had 25 items (1 weather,
20 repositories, 4 articles); all are shown except GitHub repositories 2 to 20:

```json
{
  "items": [
    {
      "source": "OpenWeatherMap",
      "title": "Athens, GR: 15.5°C, few clouds",
      "description": "Feels like 14.8°C, humidity 63%, wind 3.1 m/s.",
      "date": "2026-12-11T11:16:09+00:00",
      "category": "weather",
      "url": "https://openweathermap.org/city/264371",
      "extra": { "temperatureC": 15.51, "feelsLikeC": 14.76, "humidityPercent": 63, "windSpeedMs": 3.13, "condition": "few clouds" }
    },
    {
      "source": "GitHub",
      "title": "thangchung/awesome-dotnet-core",
      "description": ":honeybee: A collection of awesome .NET core libraries, tools, frameworks and software",
      "date": "2026-12-11T10:23:02+00:00",
      "category": "repository",
      "url": "https://github.com/thangchung/awesome-dotnet-core",
      "extra": { "stars": 21485, "forks": 2948, "language": "C#" }
    },
    {
      "source": "NewsAPI",
      "title": "Juan Manuel Méndez Rey: FOSS activity in November 2026",
      "description": "What I did in free software this month, mostly in Debian. Taken from the public records (uploads, bugs, merge requests, pull requests) and trimmed by hand.\nDebian uploads\nNew packages\n<ul>\n<li>Go: grype, syft, trivy, plus new Go libraries, mostly their depend…",
      "date": "2026-12-01T11:00:00+00:00",
      "category": "news",
      "url": "https://vejeta.com/en/blog/foss-activity-in-november-2026/",
      "extra": { "sourceName": "Vejeta.com" }
    },
    {
      "source": "NewsAPI",
      "title": "attackmap-analyzer-dotnet 0.3.0",
      "description": "C# / .NET (ASP.NET Core) ecosystem analyzer plugin for AttackMap (minimal APIs, attribute routing, EF Core, Identity, JwtBearer).",
      "date": "2026-11-25T19:02:03+00:00",
      "category": "news",
      "url": "https://pypi.org/project/attackmap-analyzer-dotnet/0.3.0/",
      "extra": { "sourceName": "Pypi.org" }
    },
    {
      "source": "NewsAPI",
      "title": "dotnet-WebView2.WinForms 1.0.4370.26",
      "description": "Python.NET bindings to the Microsoft.Web.WebView2 Winforms component",
      "date": "2026-11-23T02:35:29+00:00",
      "category": "news",
      "url": "https://pypi.org/project/dotnet-webview2-winforms/1.0.4370.26/",
      "extra": { "sourceName": "Pypi.org" }
    },
    {
      "source": "NewsAPI",
      "title": "attackmap-analyzer-dotnet 0.2.1",
      "description": "C# / .NET (ASP.NET Core) ecosystem analyzer plugin for AttackMap (minimal APIs, attribute routing, EF Core, Identity, JwtBearer).",
      "date": "2026-11-14T23:38:49+00:00",
      "category": "news",
      "url": "https://pypi.org/project/attackmap-analyzer-dotnet/0.2.1/",
      "extra": { "sourceName": "Pypi.org" }
    }
  ],
  "sources": [
    { "source": "OpenWeatherMap", "outcome": "success", "itemCount": 1, "durationMs": 302, "message": null, "cachedAt": null },
    { "source": "NewsAPI", "outcome": "success", "itemCount": 4, "durationMs": 254, "message": null, "cachedAt": null },
    { "source": "GitHub", "outcome": "success", "itemCount": 20, "durationMs": 1139, "message": null, "cachedAt": null }
  ]
}
```

`sources` holds one status per source. `itemCount` is the number of items that source
returned, before filtering.

| `outcome` | Meaning |
| --- | --- |
| `success` | Fetched live. |
| `fromCache` | Served from the cache with no external call; `cachedAt` says when it was fetched. |
| `stale` | The live call failed. The last successful result is returned, with `message` saying why and `cachedAt` its age. |
| `failed` | The live call failed and no earlier result is cached. `message` is `The source did not respond in time.` or `The source request failed.` |
| `skipped` | Not called; `message` gives the reason. |

Repeating the request within 5 minutes returns `fromCache` for every source. A stale status
looks like this:

```json
{ "source": "NewsAPI", "outcome": "stale", "itemCount": 4, "durationMs": 10012, "message": "The source did not respond in time.", "cachedAt": "2026-12-11T10:55:44.8414465+00:00" }
```

| Status | When |
| --- | --- |
| 400 | Neither `query` nor `city`, `from` later than `to`, invalid date or enum value, text too long. `errors` is keyed by the parameter name, e.g. `{"city":["Provide at least one of 'query' or 'city'."],"query":[...]}` or `{"sortBy":["The value 'popularity' is not valid for SortBy."]}` |
| 401 | Missing, invalid or expired token (empty body, `WWW-Authenticate: Bearer`) |
| 500 | Unexpected error. Failures of individual sources never produce a 500. |

### GET /api/stats

Counts every real outgoing HTTP call since startup. Each retry counts as a separate call.
Cache hits and calls rejected by an open circuit breaker are not counted, because they never
reach the external API.

`200 OK` (shortened to one API):

```json
{
  "generatedAt": "2026-12-11T10:55:44.971578+00:00",
  "fastThresholdMs": 100,
  "slowThresholdMs": 200,
  "apis": [
    {
      "api": "NewsAPI",
      "totalRequests": 1,
      "failedRequests": 0,
      "averageResponseTimeMs": 310.97,
      "fast": { "requests": 0, "averageResponseTimeMs": 0 },
      "average": { "requests": 0, "averageResponseTimeMs": 0 },
      "slow": { "requests": 1, "averageResponseTimeMs": 310.97 }
    }
  ]
}
```

The buckets are: fast `< fastThresholdMs`, average `fastThresholdMs` to `slowThresholdMs`
(inclusive), slow `> slowThresholdMs`. An API appears after its first call. Failed calls
(timeouts, 5xx, network errors) count in totals and buckets, and also in `failedRequests`.

| Status | When |
| --- | --- |
| 401 | Missing, invalid or expired token |

## Architecture

```mermaid
flowchart LR
    Api["ApiAggregator.Api<br/>controllers, auth, validation,<br/>error handling, Swagger"]
    Core["ApiAggregator.Core<br/>models, interfaces, aggregation,<br/>filter/sort, statistics, anomaly rule"]
    Infra["ApiAggregator.Infrastructure<br/>API clients, HTTP pipeline,<br/>cache, background monitor"]
    Api --> Core
    Api --> Infra
    Infra --> Core
```

`Core` has no dependency on ASP.NET Core, HTTP or Polly. `Infrastructure` implements the
`Core` interfaces, and `Api` wires everything together in `Program.cs`.

How one source is handled within a request (all sources run at the same time):

```mermaid
flowchart TD
    A["GET /api/aggregate"] --> B{"Source has what it needs?<br/>(key, query/city)"}
    B -- no --> S["skipped"]
    B -- yes --> C{"Fresh cache entry?<br/>(younger than FreshTtl)"}
    C -- yes --> FC["fromCache<br/>no external call"]
    C -- no --> P["HTTP pipeline:<br/>total timeout → retry → circuit breaker<br/>→ attempt timeout → statistics → API"]
    P -- success --> ST["store in cache → success"]
    P -- "failure / timeout" --> D{"Last good result<br/>younger than StaleTtl?"}
    D -- yes --> STALE["stale<br/>cached items + reason"]
    D -- no --> F["failed"]
```

After all sources finish, the items are combined, filtered and sorted. If the caller
disconnects, every outgoing call is cancelled and no fallback is attempted.

```
src/
  ApiAggregator.Api/             Program.cs, Controllers/, Contracts/, Authentication/,
                                 Middleware/, ModelBinding/, Swagger/
  ApiAggregator.Core/            Models/, Interfaces/, Services/, Statistics/
  ApiAggregator.Infrastructure/  Clients/, Http/, Caching/, Monitoring/, Options/,
                                 DependencyInjection/
tests/
  ApiAggregator.Tests/           Api/, Core/, Infrastructure/
```

## Configuration

All settings are in `src/ApiAggregator.Api/appsettings.json` and can be overridden with
environment variables (for example `Cache__FreshTtl=00:01:00`). The sections below are
validated at startup, and the app does not start with an invalid value.

| Section | Settings | Purpose |
| --- | --- | --- |
| `OpenWeatherMap`, `NewsApi`, `GitHub` | `BaseUrl`, `TotalTimeout` (10 s), `AttemptTimeout` (3 s), `MaxRetryAttempts` (2), `RetryBaseDelay` (0.5 s); NewsAPI and GitHub also `PageSize` (20); NewsAPI also `Language` (`en`, optional) | Per-source endpoint and resilience settings. Keys come from user-secrets. |
| `Cache` | `FreshTtl` (5 min), `StaleTtl` (1 h), `MaxEntries` (1000) | `FreshTtl`: how long a result replaces the external call. `StaleTtl`: how long it remains as a fallback; must be longer than `FreshTtl`. |
| `Statistics` | `FastThresholdMs` (100), `SlowThresholdMs` (200), `MaxSamplesPerApi` (1000) | Bucket limits and the number of timestamped samples kept per API for anomaly detection. |
| `AnomalyDetection` | `CheckInterval` (1 min), `RecentWindow` (5 min), `ThresholdPercent` (50), `MinimumRecentSamples` (3) | Background check: warn when the recent average exceeds the overall average by more than the threshold. |
| `Jwt` | `Issuer`, `Audience`, `TokenLifetime` (1 h), `SigningKey` | `SigningKey` (≥ 32 bytes) is required outside Development and must come from secrets or the environment. In Development it is generated at startup when not set. |
| `DemoUser` | `Username`, `Password` | The account allowed to request tokens. Set to `demo` / `demo-password` in `appsettings.Development.json` only; required in every other environment. |

## Tests

```bash
dotnet test
```

The suite has 176 tests and runs in about 2 seconds. It needs no internet connection and no
keys: HTTP calls go to stub handlers, time is controlled with `FakeTimeProvider`, and the
endpoint tests run the whole application in a `Testing` environment that never reads
user-secrets. Libraries: xUnit v3, NSubstitute, FluentAssertions.

| Area | What is verified |
| --- | --- |
| Aggregation | Sources run concurrently (proved with `TaskCompletionSource`, not timing); one failing source does not affect the others; timeout vs. caller cancellation; cache hit, stale fallback and failed paths |
| Filtering, sorting | Category, inclusive date range, undated items, every sort field and direction, relevance scoring |
| API clients | Request URLs and headers, JSON mapping, skip reasons, error handling; API keys never appear in exceptions or logs |
| Resilience | Real pipeline: retry on 503, no retry on 400, attempt timeouts, circuit opens after 5 failures |
| Cache | Fresh vs. stale lifetimes, replacing an entry, key normalization |
| Statistics | Exact counts under 40 concurrent writers, consistent snapshots while writing, bucket boundaries, bounded samples; retries counted, cache hits and open-circuit calls not counted |
| Endpoints | Validation errors (400), date binding, ProblemDetails for 500, `/api/stats` end to end |
| Authentication | 401 without token, with a forged, expired or malformed token; 200 with an issued token; wrong credentials; Swagger marks only protected endpoints |
| Anomaly detection | Threshold (strictly greater), window boundary, minimum samples, runs every interval, survives a failing check |
| Configuration | Invalid settings stop startup; the demo account exists only in Development settings |

## Adding a new API

1. **Options.** In `Infrastructure/Options`, add a class that derives from
   `ExternalApiOptions` (which provides `BaseUrl`, timeouts and retries) and declares its
   section name:
   ```csharp
   public sealed class SpotifyOptions : ExternalApiOptions
   {
       public const string SectionName = "Spotify";
       public string? ApiKey { get; set; }
   }
   ```
2. **Client.** In `Infrastructure/Clients/<Name>`, implement `IExternalApiClient`:
   - `Name`: the source name shown in responses and statistics.
   - `GetSkipReason`: return a reason when the request cannot be served (no key, missing
     parameter), otherwise `null`.
   - `FetchAsync`: call the API through the injected `HttpClient` and map the results to
     `AggregatedItem`.
   `GitHubClient` is a short example to follow.
3. **Register it** in `InfrastructureServiceCollectionExtensions.AddInfrastructure`:
   ```csharp
   services.AddExternalApiClient<SpotifyClient, SpotifyOptions>(SpotifyOptions.SectionName, SpotifyClient.SourceName);
   ```
4. **Configure it.** Add a `"Spotify"` section with `BaseUrl` to `appsettings.json`, and put
   the key in user-secrets.
5. **Test it.** Add client tests with `StubHttpMessageHandler`, as in `GitHubClientTests`.

The new source then gets parallel execution, retries, timeouts, the circuit breaker,
caching, stale fallback, statistics and anomaly detection without further changes.

## Design decisions

- **Resilience uses `Microsoft.Extensions.Http.Resilience`** (the standard handler, built on
  Polly), configured per source. A small handler converts Polly's timeout exception to
  `TimeoutException`, so `Core` stays independent of Polly. `HttpClient.Timeout` is
  disabled so that only the pipeline's timeouts apply.
- **Source failures become statuses.** The response always says which sources succeeded,
  came from the cache, are stale, failed or were skipped. Caller cancellation is treated
  separately from a timeout: it stops all work instead of returning stale data.
- **One cache entry per source and parameters, with two ages.** An entry is kept for
  `StaleTtl`; it replaces the external call while it is younger than `FreshTtl` and serves
  as a fallback after that. The key contains only the parameters sent to the external API
  (normalized `query` and `city`), so changing filters or sort order still hits the cache.
  The cache has its own size-limited `MemoryCache`, because keys come from user input.
  Failures are never cached.
- **Statistics are thread-safe without locks.** Each API's counters are one immutable
  object, replaced with `Interlocked.CompareExchange`. Totals stay exact, and every snapshot
  is internally consistent: the buckets always add up to the total, and the average matches
  the counted calls. The measuring handler sits inside the resilience pipeline, so it sees
  every real attempt.
- **JWT uses a demo account.** Tokens are signed with HMAC-SHA256 and validated with a
  30-second clock skew instead of the default 5 minutes. Credentials are compared in constant
  time. The Development defaults (`demo` / `demo-password` and the generated key) let the app
  run straight after clone, and no real secret is committed; other environments must
  configure both or the app does not start.
- **No HTTP-to-HTTPS redirect.** API clients do not reliably follow redirects, and a bearer
  token sent over plain HTTP is already exposed before a redirect could happen. HTTPS belongs
  to the hosting layer (an HTTPS-only endpoint or a TLS-terminating proxy). Locally the app
  runs on `http://localhost:5169`; the `https` launch profile (`https://localhost:7013`)
  is available when a trusted development certificate is installed.
- **Anomaly detection separates the rule from the timer.** `PerformanceAnomalyDetector` in
  `Core` compares the recent window, taken from timestamped samples, with the overall
  average, taken from the exact counters. `PerformanceAnomalyMonitor` runs it with a
  `PeriodicTimer` on `TimeProvider`, so tests drive the schedule with a fake clock. A failing
  check is logged and never stops the host.

## Known limitations

- **Cache stampede:** concurrent requests that miss the same key all call the external API.
  Per-key locking would prevent it, but it is not needed at this scale.
- **In-memory state:** the cache and the statistics reset on restart and are not shared
  between instances. Several instances would need a distributed cache and a metrics backend
  such as OpenTelemetry.
- **No rate limiting on `/api/auth/token`,** so repeated password guessing is not throttled.
  ASP.NET Core's built-in rate limiter would cover it.
- **Single demo user,** with no user store, refresh tokens or revocation. A real deployment
  would rely on an identity provider.
- **The overall average includes the recent window,** which slightly dampens anomaly
  detection right after startup. While an anomaly lasts, a warning is logged every check,
  without deduplication.
- **Free-tier quotas:** NewsAPI's Developer plan allows 100 requests per day, and anonymous
  GitHub search is rate-limited. When a quota is exceeded the source reports `failed`, or
  `stale` if a cached result exists.
