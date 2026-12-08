# Architecture overview: Harmony

> The current state of the system. Update it in the same pull request as any change that alters what is written here. Marked "(inferred - confirm)" where it was derived from code and not yet confirmed by the team.

## Purpose and context

Harmony is a free, self-hosted project management tool: Kanban boards, Scrum projects with sprints and retrospectives, automations, and a GitHub integration, with instant updates across connected clients (README). Users work in a Blazor WebAssembly client; everything server-side is a set of .NET 10 services behind an Ocelot API gateway.

```mermaid
flowchart LR
    user([Team member]) --> client[Harmony.Client<br/>Blazor WASM]
    github([GitHub]) -- webhooks --> gw
    client --> gw[Harmony.ApiGateway<br/>Ocelot]
    gw -- /core --> api[Harmony.Api]
    gw -- /automations --> auto[Harmony.Automations]
    gw -- /sourcecontrol --> sc[Harmony.Integrations.SourceControl]
    gw -- /signalRHub --> sr[Harmony.SignalR]
    api <-- gRPC --> auto
    api <-- gRPC --> sc
    notif[Harmony.Notifications] -- gRPC --> api
    api --> sql[(SQL Server or PostgreSQL<br/>Harmony)]
    auto --> mongo[(MongoDB)]
    sc --> mongo
    auto --> jobsA[(Automations.Jobs DB<br/>Hangfire)]
    notif --> jobsN[(Notifications.Jobs DB<br/>Hangfire)]
    api -- publish --> mq{{RabbitMQ}}
    mq --> auto
    mq --> notif
    mq --> sr
    api --> redis[(Redis)]
    sr --> redis
    notif --> brevo([Brevo email])
    notif --> algolia([Algolia search])
```

## Building blocks

Dependencies are project references taken from the `.csproj` files.

| Project | Responsibility | Depends on |
|---|---|---|
| `Core/Harmony.Domain` | Entities and enums | - |
| `Core/Harmony.Application` | CQRS commands/queries (Mediator), FluentValidation, Mapperly mappers, gRPC protos, broker constants, contracts | Domain, Shared |
| `Core/Harmony.Application.SourceControl` | Source-control features (branches, pushes, pull requests) | Application |
| `Core/Harmony.Application.Automations` | Automation requests (rules and templates) that only Automations handles; kept out of Application so the Api's dispatcher does not see them | Application |
| `Shared/Harmony.Shared` | Constants, localization, helpers shared with the client | - |
| `Infrastructure/Harmony.Persistence` | EF Core `HarmonyContext`, ASP.NET Identity, JWT bearer | Application, Domain |
| `Infrastructure/Harmony.Persistence.Migrations.SqlServer` / `.PostgreSql` | EF Core migrations per database provider | Persistence |
| `Infrastructure/Harmony.Infrastructure` | Repositories (EF Core, Dapper, MongoDB driver), Algolia, gRPC clients | Application, Persistence |
| `Infrastructure/Harmony.Messaging` | RabbitMQ publisher (`notifications` topic exchange), RabbitMQ health check | Application |
| `Infrastructure/Harmony.Caching` | EasyCaching, in-memory or Redis (`CacheProvider`) | Application |
| `Infrastructure/Harmony.Logging` | Serilog configuration, optional Elasticsearch sink | - |
| `Services/Harmony.Api` | Core REST API (controllers) and gRPC server (Card, UserCard, Board, Workspace, User, UserNotification services); owns the Harmony database; migrates and seeds it at startup | ServiceDefaults, Application, Caching, Infrastructure, Logging, Messaging, Persistence (+ migrations) |
| `Services/Harmony.Automations` | Automation rules in MongoDB, Hangfire jobs, gRPC `AutomationService`; consumes `notifications.automation` | ServiceDefaults, Application, Application.Automations, Caching, Infrastructure, Logging, Messaging, migrations, Shared |
| `Services/Harmony.Notifications` | Email notifications (Brevo) and search-index updates via Hangfire; consumes `email_notifications` and `search_index_notifications` | ServiceDefaults, Application, Infrastructure, Logging, Messaging, Persistence (+ migrations) |
| `Services/Harmony.SignalR` | SignalR hub for real-time updates; Redis backplane; consumes `notifications.signalr` | ServiceDefaults, Application, Application.SourceControl, Logging, Messaging |
| `Integrations/Harmony.Integrations.SourceControl` | GitHub webhook endpoint (`GithubController`), source-control activity in MongoDB, gRPC `SourceControlService` | ServiceDefaults, Application(.SourceControl), Infrastructure, Logging, Messaging, Persistence |
| `ApiGateways/Harmony.ApiGateway` | Ocelot routing (`ocelot.json`, `ocelot.docker.json`) and aggregated Swagger | ServiceDefaults |
| `Web/Harmony.Client` + `Harmony.Client.Infrastructure` | Blazor WebAssembly UI (MudBlazor), JWT auth state in local storage, SignalR client; calls only `gatewayUrl` | Application, Application.Automations, Application.SourceControl, Shared |
| `Aspire/Harmony.AppHost` | Local orchestration of containers and services, startup order | all hosts |
| `Aspire/Harmony.ServiceDefaults` | OpenTelemetry, service discovery, HTTP resilience, default health checks | - |

## Key flows

1. **A user changes a card.** The client calls the gateway (`/core/...`), which routes to `Harmony.Api`. A command handler in `Harmony.Application`, dispatched by Mediator, updates the Harmony database and publishes a message to the `notifications` topic exchange in RabbitMQ.
2. **Fan-out of that change.** `Harmony.SignalR` consumes `notifications.signalr` and pushes the update to connected clients (Redis backplane). `Harmony.Automations` consumes `notifications.automation` and runs matching automations (for example sum up story points, sync parent and child issues), calling back into the Api over gRPC. `Harmony.Notifications` consumes `email_notifications` (emails via Brevo) and `search_index_notifications` (Algolia index).
3. **GitHub activity.** GitHub posts webhooks to `Harmony.Integrations.SourceControl` (through the gateway, `/sourcecontrol/...`) (inferred - confirm). It processes a delivery only when its `X-Hub-Signature-256` matches `GitHubConfiguration:WebhookSecret`, one delivery per repository at a time (#40). It stores branches, pushes and pull requests in MongoDB and publishes broker events; the Api reads source-control data over gRPC.

## Data

- **Harmony database** (SQL Server or PostgreSQL, chosen by `DatabaseProvider`): owned by `Harmony.Api` through EF Core `HarmonyContext` and ASP.NET Identity. Migrations live in the two `Persistence.Migrations.*` projects and are applied at Api startup (`Database.Migrate()`), followed by seeding: roles and permissions always; the two demo accounts (published password) only in Development; outside Development, the administrator named by `InitialAdministrator`, if set; then expired sessions are deleted (#44). `identity.UserSessions` holds one row per signed-in device, with only the SHA-256 hash of its renewal token.
- **Harmony.Automations.Jobs** and **Harmony.Notifications.Jobs** (same provider): Hangfire storage plus the services' own EF contexts (`AutomationContext`, `NotificationContext`), migrated at each service's startup.
- **MongoDB**: automation rules (Automations) and source-control activity (SourceControl).
- **Redis**: distributed cache (`CacheProvider=Redis`) and SignalR backplane.
- **Files**: card attachments are served from the Api's `Files/` folder (static files) (inferred - confirm).
- Retention: not defined in code.

## Integrations

| Direction | Counterpart | Mechanism | Owner |
|---|---|---|---|
| Inbound | Blazor client | REST + SignalR through the Ocelot gateway | Api, SignalR |
| Inbound | GitHub | Webhooks (`GithubController`) | Integrations.SourceControl |
| Internal | Api <-> Automations, Api <-> SourceControl, Notifications -> Api | gRPC (HTTPS, server certificate validation disabled) | each service |
| Internal | Api, SourceControl -> Automations, Notifications, SignalR | RabbitMQ: topic exchange `notifications`; queues `notifications.automation`, `notifications.signalr`, `email_notifications`, `search_index_notifications` | Messaging |
| Outbound | Brevo | Transactional email API (`BrevoSettings`); `GmailSettings` is also bound | Notifications |
| Outbound | Algolia | Search index (`AlgoliaConfiguration`); the Api itself searches the database (`SearchEngine.Database`) | Notifications |

## Cross-cutting concerns

- **Authentication and authorization:** ASP.NET Identity users in the Harmony database; the Api issues and validates JWT bearer tokens ([ADR 2026-12-03-identity-tokens-and-sessions](../adr/2026-12-03-identity-tokens-and-sessions.md), #44):
  - **Tokens.** HS256 access tokens signed with `IdentityConfiguration:SigningKey` (at least 32 bytes; required outside Development; a random key per run, with a Warning, in Development; the key once published in this repository is refused everywhere). Issuer, audience, algorithm and lifetime are validated, with no clock skew. Access tokens last `AccessTokenMinutes` (15).
  - **Sessions.** Each sign-in starts a session per device: its renewal token is single-use and rotated on every renewal, only its hash is stored, and it ends after `SessionIdleDays` (7) without use or `SessionAbsoluteDays` (30) after sign-in. A user has at most `MaxSessionsPerUser` (10); the least recently used ends first. Every refused renewal is 200 `["Invalid Client Token."]`. The client renews once for all waiting requests (`TokenRenewalCoordinator`).
  - **Sign-in.** One answer for an unknown account, a wrong password and a locked account, with one password-hash verification each. `LockoutAttempts` (5) failures lock an account for `LockoutMinutes` (15), whatever its `LockoutEnabled` flag. `SignInRequestsPerMinute` (10) per client address, then 429 with `Retry-After`. The client address comes from `X-Forwarded-For` only through `TrustedProxies` (loopback by default); the gateway appends the caller's address (`ForwardedForHandler`). Outside Development the published password is refused.
  - **Passwords.** 12 to 128 characters, not the published password, not the account's email or username (`PasswordPolicy`, `HarmonyPasswordValidator`); existing passwords keep working.

  The gateway has no `AuthenticationOptions` on its routes, so it forwards without validating tokens, and Automations, Notifications, SignalR and SourceControl do not configure authentication (inferred - confirm). SourceControl's GitHub webhook checks each delivery's signature instead (#40):
  - **Signed deliveries only.** `X-Hub-Signature-256` must be the HMAC-SHA256 of the body under `GitHubConfiguration:WebhookSecret`, compared in constant time; otherwise 401. While no secret is configured, every delivery gets 503.
  - **Failures are not hidden.** A delivery whose processing throws gets 500, and one that waits longer than `GitHubConfiguration:WebhookLockTimeout` (5 seconds) for another delivery of the same repository gets 503. GitHub does not redeliver on its own; the failed delivery shows in the webhook's Recent Deliveries, where it can be redelivered.
  - **One delivery per repository at a time,** in process; the deployments run one SourceControl replica.

  The Api enforces its own rules ([ADR 2026-11-27-api-authorization-model](../adr/2026-11-27-api-authorization-model.md), #25):
  - **Login-required default.** An authorization fallback policy (`AddJwtAuthentication`) requires an authenticated user on every endpoint the Api routes, including ones without an attribute and requests that match no endpoint. Anonymous: 401 with the result envelope `["You are not Authorized."]`; expired login: 401 with `["The Token is expired."]`.
  - **Explicitly anonymous, and nothing else:** the six public endpoints (`POST api/identity/token`, `POST api/identity/token/refresh`, `POST api/identity/user`, `GET api/identity/user/confirm-email`, `POST api/identity/user/forgot-password`, `POST api/identity/user/reset-password`; `[AllowAnonymous]`), `/healthz/ready` and `/healthz/live`, the `/Error` page that the exception handler re-runs, and the six gRPC services (`.AllowAnonymous()` in `Program.cs`, until R-09).
  - **Middleware that answers before routing, so the fallback policy does not apply:** CORS preflight (`UseCors` runs first), the web root's static files and `/Files` (R-13), and in Development only the API explorer (`/swagger`).
  - **Administration by permission.** The 8 role and user administration actions require their permission policy (for example `Permissions.Roles.View`); renaming a role also needs `Permissions.Roles.Edit`. The seeder gives the `Administrator` role every permission at startup. A missing permission gets 403 with `["You are not authorized to access this resource."]`.
  - **Own data from the login.** `GET api/identity/account` and `GET api/UserNotifications` read the caller's own data from the token's name-identifier claim. No REST endpoint reads another user's data by ID outside administration and resource scopes.
  - **Board and workspace access** ([ADR 2026-11-30-board-and-workspace-membership-authorization](../adr/2026-11-30-board-and-workspace-membership-authorization.md), #27). One step in the request dispatcher's pipeline, `ResourceAuthorizationBehavior`, checks every request type that declares its IDs (`IResourceRequest`) before the handler runs. A guard test fails for any request type that neither declares nor sits on a reviewed list of own-data and internal requests.
    - **Owning board.** The step resolves the owning board or workspace from the stored data (a card's list or issue type, a checklist's card, and so on) and writes it into the request; a body board ID is ignored. Every other board item the request names must be on the same board. A retrospective board takes its access from its parent board, so it has no members of its own: adding a card member, or adding, re-roling or removing a board member on it is refused with 403, its member list and member search use the parent's members, and an Admin row on it does not count as a board's only Admin when a workspace member is removed (#30).
    - **Access level, in this order:** the board role (Admin, Member, Observer); on a Workspace or Public board, a workspace member (the creator counts as one) is a Member; on a Public board, anyone else is a public reader; otherwise none. `read` needs any level, `change` needs Member or Admin, member management needs Admin. Workspace endpoints need workspace membership; managing the workspace needs its creator.
    - **Refusals.** What the caller cannot see, or what does not exist, is 404 `["The requested item was not found."]` (code `NotFound`). What they can see but may not do is 403 `["You are not authorized to access this resource."]` (code `UnauthorisedAccess`). A membership conflict is 409 (code `Conflict`). Each 404 or 403 is logged once at Information with the user ID, request type, resource kind and ID, and required access.
    - **Rules in the handlers:** only workspace members can be added to a board, and only by a board Admin; a board keeps at least one Admin; the workspace creator cannot be removed; removing a workspace member also removes their board memberships in that workspace, unless that would leave a board without an Admin; only a comment's author edits or deletes it; searches and workspace board lists show only boards the caller can see. The Admin rule holds when member changes arrive at the same time (#35): a role change, a board removal and a workspace removal check it and store their change in one Read Committed transaction that first locks the workspace's row (`IWorkspaceLock`), and evict the cache and publish only after it commits ([ADR 2026-12-08](../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md)). Member changes in one workspace therefore run one at a time, and a workspace edit, rename or status change may wait for one to finish. Plain reads of the workspace and new boards in it do not wait.
    - **The only ways in** (NFR-201), apart from internal calls: board access by creating the board (Admin), by being added by a board Admin from among the workspace's members, by workspace membership on a Workspace or Public board, or as a read-only public reader on a Public board; workspace membership by creating the workspace or by being added by its creator.
    - **Internal calls are not checked.** gRPC requests (detected from the endpoint's `GrpcMethodMetadata`, never from a header) skip the step and the handler rules, until R-09. The gRPC `AddUserCard` still adds any user to a card and to the board as Member. The `harmony-trusted-client` header grants nothing on REST.
    - **Caching.** Access answers are not cached; each request reads 2 to 5 small queries. The board member list (5 minutes) is cleared through `ICacheService` on every membership or role change. With more than one Api instance, use `CacheProvider=Redis`; with the in-memory cache, other instances keep showing the old member list until it expires.
- **Observability:** `Harmony.ServiceDefaults` adds OpenTelemetry traces, metrics and logs (OTLP, the Aspire dashboard locally); Serilog writes to the console and optionally Elasticsearch (`ElasticConfiguration:Uri`, empty disables it). Every service exposes `/healthz/ready` (database, RabbitMQ or MongoDB checks) and `/healthz/live`.
- **Resilience:** Polly retry policies (`AddRetryPolicies`), `Microsoft.Extensions.Http.Resilience` from ServiceDefaults; the RabbitMQ publisher connects in the background with wait-and-retry.
- **Configuration and secrets:** `appsettings.json` / `appsettings.Production.json` per service with sections `ConnectionStrings`, `DatabaseProvider`, `BrokerConfiguration`, `MongoDB`, `RedisConnectionString`, `CacheProvider`, `AppEndpointConfiguration`, `AppConfiguration`, `AlgoliaConfiguration`, `BrevoSettings`, `GmailSettings`, `ElasticConfiguration`, `GitHubConfiguration` (SourceControl's webhook secret), `IdentityConfiguration` (the Api's signing key, token, session, lockout and rate-limit settings, trusted proxies) and `InitialAdministrator` (an optional first administrator, outside Development). No signing key is committed (a test fails if one is): under Aspire, the AppHost generates it (`jwt-signing-key`) and keeps it with the generated passwords and the GitHub webhook secret in its user secrets (`Parameters:*`), and injects all of these as environment variables. Docker Compose reads secrets from `.env` (see `.env.example`), including `HARMONY_JWT_SIGNING_KEY`, which it requires, and the optional `HARMONY_ADMIN_EMAIL` and `HARMONY_ADMIN_PASSWORD`. Kubernetes reads them from the `harmony-secrets` Secret: `jwt-signing-key` (required), `admin-email` and `admin-password` (optional).
- **Localization:** resource files (`Resources/`) on the Api and SourceControl; the client picks the culture from stored preferences.

## Deployment

- **Local:** `aspire run` (or `dotnet run --project src/Aspire/Harmony.AppHost`) starts SQL Server or PostgreSQL, MongoDB, RabbitMQ, Redis and optionally Elasticsearch + Kibana as persistent containers with named volumes (`harmony-*-data`), then every service in dependency order (`WaitFor`). `Harmony:DatabaseProvider` selects `SqlServer` (default), `PostgreSQL` or `LocalSqlServer`. The client runs at https://localhost:7096.
- **Containers:** each host has a `Dockerfile`; `docker-compose.yml` (SQL Server) and `docker-compose.postgres.yml` (PostgreSQL override) run the full stack with an Aspire dashboard container. The Api runs as Production there (#44); the other services run as Development. The default network has a fixed subnet (`HARMONY_SUBNET`, default `172.30.0.0/24`) and gives the gateway a fixed address (`HARMONY_GATEWAY_IP`, default `172.30.0.254`, outside the dynamic range `HARMONY_IP_RANGE`); the Api trusts `X-Forwarded-For` only from that address. On Docker Desktop every caller reaches the containers from the network's Docker gateway address, so all callers share one sign-in rate limit there; on Linux only remote callers keep their own address, and callers on the host itself also arrive from that address. The header of `docker-compose.yml` gives the upgrade steps from 3.0.0.
- **Kubernetes:** Kustomize base in `.k8s/base` (apps and infra) with `sqlserver` and `postgres` overlays (`kubectl apply -k .k8s/overlays/<provider>`). The Api runs as Production and trusts the pod network (`10.1.0.0/16`, Docker Desktop's) for `X-Forwarded-For` (#44); `.k8s/README.md` gives the upgrade steps and how to set another cluster's pod network.
- **CI/CD:** `.github/workflows/ci.yml` builds, tests and format-checks every pull request to `develop`, `main` and `release/**` (job `Build and test`). A separate job, `Integration tests`, runs in parallel on the same triggers: it runs the integration test command (AGENTS.md) against SQL Server, PostgreSQL, MongoDB and Redis containers on the runner's Docker, then the Api test command (Api host and authorization matrix, on a PostgreSQL container), and publishes the results and coverage of both. These workflows sit next to the SDLC workflows (`sdlc-gates.yml`, `copilot-setup-steps.yml`). There is no release pipeline. Agent evals are not run in CI; run them locally with `./evals/run-evals.ps1`. How releases reach production and how they are rolled back is not described in the repository (inferred - confirm).

## Known issues and technical debt

Recorded from one run on 2026-11-25 (`dotnet build Harmony.slnx`, SDK 10.0.404); not fixed in the setup branch.

- **Unit tests cover only part of the Application layer** (added 2026-11-26, #5). `tests/Harmony.Application.UnitTests` (xUnit v3 on Microsoft.Testing.Platform, see the testing-strategy ADR) covers:
  - the card helpers, the issue-type filter and the query-filter builder;
  - the mappings with custom rules. Since #46 they run on Mapperly: a destination member that nothing fills is a build error, a test lists the 21 members left unmapped on purpose, and tests pin each mapping's output as AutoMapper produced it;
  - one reference handler test (`UpdateCardTitleCommandHandler`).

  The CI workflow (`.github/workflows/ci.yml`, R-02) builds and runs them on every pull request. Still missing: tests against the broker, the other services and the Blazor client.
- **The authorization matrix proves every endpoint's scope, with no known gaps left** (added 2026-11-26, #22; updated 2026-11-27, #25, and 2026-11-30, #27). `tests/Harmony.Api.IntegrationTests` runs `Harmony.Api`'s own startup in memory on a throwaway PostgreSQL database (needs Docker, see AGENTS.md). It checks every controller action against [the matrix file](../../tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md), which states each endpoint's scope, its required access and its known gaps:
  - **No endpoint lets an anonymous caller in** except the six public ones (anonymous baseline 0). #25 closed the 94 gaps with the login-required default (Cross-cutting concerns).
  - **All 80 resource endpoints hide another user's workspace or board from a logged-in user who is not a member** with 404 (non-member baseline 0). #27 closed the 80 gaps.
  - **Five role rules (264 rows) prove the access levels:** an Observer and a public reader only read, a workspace member changes Workspace boards, a board Member cannot manage members, and a workspace member cannot manage the workspace. Each refused row also proves that nothing was stored, written or published.
  - **The 8 administration endpoints refuse a logged-in user without their permission** with 403 (the matrix's admin rule, no known gaps).

  A new endpoint fails the tests until its line states its scope, and a closed gap fails until its mark is removed. The six gRPC services, the health checks, the API explorer and the `/Files` static files are outside the matrix, with their own tests where they are routed (R-09, R-13). The everyday test command does not run these tests; the `Integration tests` CI job does.
- **The six gRPC services are reachable without a login** (added 2026-11-27, #25). Automations and Notifications call them without a token, so they are explicitly anonymous until R-09 adds service authentication. Anyone who reaches the Api's own port can read users (with emails), boards, cards and workspaces, move a card, sync story points and add a card member. None of them touches roles, permissions or role membership. The gateway forwards `/core/{everything}` over HTTP/1.1, which gRPC cannot use, so they are not reachable through the gateway (inferred - confirm).
- **Two endpoints list every user of the server** (added 2026-11-30, #27, Flagged concern 7). `GET api/Board/{id}/members/search`, which a public reader can call on a Public board, and `GET api/Workspace/{id}/members` with `membersOnly=false`. A roadmap item ("Later") tracks limiting the user directory.
- **A workspace's Public switch does nothing** (added 2026-11-30, #27, Flagged concern 8). It is stored and shown in the create dialog, but no rule reads it; only board visibility matters. A roadmap item ("Later") tracks defining or removing it.
- **Boards with no Admin cannot have their members managed** (added 2026-11-30, #27, Flagged concern 6). Before #27, an Admin could remove themselves; such boards keep working for their members, but nobody can add, remove or change members. A roadmap item ("Later") tracks a fix if installations need one.
- **Compose and Kubernetes run every service except the Api as Development** (added 2026-11-27, #25; updated 2026-12-03, #44). `docker-compose.yml` and `.k8s/base/kustomization.yaml` set `ASPNETCORE_ENVIRONMENT=Development`, and since #44 the Api alone overrides it with Production. Because the Api serves `swagger/v1/swagger.json` only in Development, the gateway's aggregated Swagger (MMLib.SwaggerForOcelot) has no core API section in these deployments. A roadmap item ("Later") tracks running the other services as Production.
- **Permission changes take effect only with a new token** (added 2026-11-27, #25; updated 2026-12-03, #44). Permissions travel in the login, so a user who loses a permission keeps it until their access token expires, at most 15 minutes, or is renewed: a renewal reads the current roles and permissions.
- **Trusting a proxy network trusts everything in it** (added 2026-12-03, #44, Flagged concern 3). Compose and Kubernetes trust their own service network for `X-Forwarded-For`, so anything inside it can claim any client address and escape the per-address sign-in limit; lockout still applies per account. Behind an ingress or load balancer, its network must be added to `TrustedProxies`, or every caller shares its address and one limit.
- **Installs that do not upgrade stay exposed** (added 2026-12-03, #44, Flagged concern 4). The signing key and demo password that 3.0.0 and earlier shipped stay in git history: anyone can mint an administrator's token for, or sign in to, an install that still uses them. The release ships a GitHub security advisory and leads its notes with the upgrade steps.
- **Demo accounts with the published password cannot be recovered outside Development** (added 2026-12-03, #44, Flagged concern 5). On an upgraded install, `john@harmony.com` can no longer sign in, forgot-password sends no email (TODO in `UserService`), and no endpoint lets an administrator set another user's password. Only the `InitialAdministrator` account is recovered at startup. The upgrade notes in `harmony-docs` say so.
- **Sign-in limits are per Api instance** (added 2026-12-03, #44, Flagged concern 7). The rate-limit counters are in memory, so with N Api replicas the effective limit is N times `SignInRequestsPerMinute`. The deployments run one replica; Redis-backed counters would be needed for more.
- **Lockout can keep an account locked** (added 2026-12-03, #44, Flagged concern 8). Anyone who knows an email can fail 5 sign-ins every 15 minutes, slowed by the per-address limit. Signed-in users are not affected, because their sessions keep renewing.
- **A user with `Permissions.Users.Edit` can grant themselves any role except `Administrator`** (added 2026-11-27, #25), including a custom role with more permissions. Only an administrator can add or remove the `Administrator` role. Today only `Administrator` holds permissions, so the risk appears once an administrator delegates; a stricter rule (granting only roles whose permissions you hold) would be a new roadmap item.
- **A user with `Permissions.RoleClaims.Edit` who is not an administrator can set any role's permissions** (added 2026-11-27, #25), including `Basic`, their own custom role and `Administrator`. `RoleService.UpdatePermissionsAsync` refuses changes to the `Administrator` role only when the caller *is* an administrator, and checks no other role. The same delegation risk as the `Users.Edit` entry above, and the same stricter rule would close it.
- **Integration tests cover the data layer and the cache only** (added 2026-11-26, #19). `tests/Harmony.Infrastructure.IntegrationTests` runs against throwaway SQL Server, PostgreSQL, MongoDB and Redis containers (Testcontainers; needs Docker, see AGENTS.md). It covers:
  - the migrations of `HarmonyContext`, `AutomationContext` and `NotificationContext` on both providers, and a check that no model change lacks a migration;
  - board load, board access and the user's board list, backlog reorder (#11), workspace card search (#17) and card repository counts and positions, on both providers;
  - the MongoDB automation and source-control stores;
  - reading card summaries from the cache (`ICacheService.HashMGetFields`) on the in-memory and Redis providers (#29, #32). The Api tests always use the in-memory cache.

  The everyday test command does not run them; the `Integration tests` CI job does. They pin these known-wrong behaviours, each with a `_KnownIssue` test named in [the roadmap](../roadmap.md) (Later, "Known defects found by R-03"):
  - loading a board ignores the cards-per-list limit (R-22);
  - workspace card search is case-sensitive on PostgreSQL and case-insensitive on SQL Server;
  - the next card serial number is a count of the board's cards, so it would repeat if a card were deleted (R-22).
- **576 build warnings, 0 errors** on a clean build, on Windows and Linux, all from code. CI fails a pull request whose code warnings exceed the baseline of 576. NuGet audit warnings are reported but not counted, because they depend on the live advisory database; there are none since #46 removed AutoMapper and its 90 NU1903 warnings. The count includes duplicates: the unused-import warnings in `automations.proto` are reported once per project that compiles it. Mostly nullable reference types (CS8618 x264, CS8602 x134, CS8632, CS8604, CS8625, CS8600, CS8603, CS8601), plus unused fields (CS0169, CS0414) and MUD0002 (attribute casing in `Board.razor`).
- **Formatting:** `dotnet format --verify-no-changes` fails with 1,017 whitespace diagnostics in 220 files; there is no `.editorconfig`.
- **gRPC clients accept any server certificate** (`DangerousAcceptAnyServerCertificateValidator`) in the Api and Automations.
- **CORS allows any origin with credentials** (`SetIsOriginAllowed(_ => true)`) in the Api, SignalR and the gateway.
- **Unused SQL Server-only code:** `BoardService.LoadBoardOld` / `LoadBoardListCardsOld` (stored procedures through `SqlConnection`) and `AddHarmonyDatabase` in `Harmony.Notifications` are never called; they would fail on PostgreSQL.

## Decision index

| ADR | Decision | Status |
|---|---|---|
| [2026-11-25-microservices-grpc-and-rabbitmq](../adr/2026-11-25-microservices-grpc-and-rabbitmq.md) | Microservices behind an Ocelot gateway; gRPC for queries, RabbitMQ for events | accepted |
| [2026-11-25-sql-server-and-postgresql](../adr/2026-11-25-sql-server-and-postgresql.md) | Support SQL Server and PostgreSQL with one migrations project per provider | accepted |
| [2026-11-25-aspire-local-orchestration](../adr/2026-11-25-aspire-local-orchestration.md) | .NET Aspire for local orchestration and observability; Compose and Kubernetes for deployment | accepted |
| [2026-11-26-testing-strategy](../adr/2026-11-26-testing-strategy.md) | xUnit v3 on Microsoft.Testing.Platform with NSubstitute, Shouldly and coverlet.MTP; tests in a separate `tests/` tree | accepted (rule 7 superseded in part) |
| [2026-11-26-test-traceability-tags](../adr/2026-11-26-test-traceability-tags.md) | Every test carries a `Requirement` trait, or a `Bug` trait for a Track S bug fix; one shared guard in `tests/Shared/` | accepted |
| [2026-11-27-api-authorization-model](../adr/2026-11-27-api-authorization-model.md) | The core API requires a login by default (fallback policy), opens endpoints only by explicit marker, and guards administration with permission policies | accepted (R-07, #25) |
| [2026-11-30-board-and-workspace-membership-authorization](../adr/2026-11-30-board-and-workspace-membership-authorization.md) | Board and workspace access is checked in one step of the request dispatcher's pipeline on server-resolved resources: 404 when the caller cannot see the resource, 403 when their access level does not allow the request; requests declare their required access (fail closed) | accepted (R-08, #27) |
| [2026-12-03-identity-tokens-and-sessions](../adr/2026-12-03-identity-tokens-and-sessions.md) | The Api issues 15-minute HS256 access tokens signed with a key from secrets (issuer, audience and algorithm validated) and renews them through hashed per-device sessions; sign-in is rate-limited per client address in the Api and locked out per account | accepted (R-11, #44) |
| [2026-12-04-source-generated-mapping-and-dispatch](../adr/2026-12-04-source-generated-mapping-and-dispatch.md) | Only OSI-licensed packages; objects are mapped with Mapperly (unmapped members are build errors) and requests dispatched with Mediator (handlers per request scope), both generating their code at build time | accepted (R-14, #46) |
| [2026-12-08-check-then-write-rules-lock-the-owning-row](../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md) | A rule that reads stored rows and then writes first locks one row that owns them all (`FOR NO KEY UPDATE` on PostgreSQL, `UPDLOCK, ROWLOCK` on SQL Server), then reads, checks and writes in one Read Committed transaction, calling only the database until it commits; first used by board and workspace member changes, which lock the workspace's row | proposed (#35) |
