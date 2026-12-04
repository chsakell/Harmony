# Harmony

Open-source project management tool (Kanban boards, Scrum sprints, automations, GitHub integration) built as .NET 10 microservices behind an Ocelot gateway with a Blazor WebAssembly client, for teams that self-host it.

## Commands

Run these from the repository root. All must pass before any task is reported complete; paste their output.

- Build: `dotnet build Harmony.slnx` - healthy output ends with `0 Error(s)`. A clean build reports 576 warnings, all from code, and no NuGet audit warnings; a new NuGet audit warning (NU19xx) means a package has a new advisory. CI fails a pull request whose code warnings exceed `WARNING_BASELINE` in `.github/workflows/ci.yml` (see Known issues in the overview); do not add new ones. An incremental build can report a few fewer, because unchanged gRPC code is not regenerated.
- Test: `dotnet test --solution Harmony.slnx` - all tests pass; never skip or delete a failing test. `global.json` opts into Microsoft.Testing.Platform (xUnit v3); test projects live in `tests/`. Run one requirement's tests with `dotnet test --solution Harmony.slnx --filter-trait "Requirement=FR-006" --ignore-exit-code 8` (or `"Bug=<issue>"` for a Track S bug fix). Without `--ignore-exit-code 8`, a test project with no matching tests fails the run with exit code 8 ("Zero tests ran"); with it, check that the summary's `total` is above 0. Every run writes a Cobertura coverage report to `TestResults/<project>/coverage.cobertura.<timestamp>.xml` (git-ignored) with no extra options. To write results elsewhere, pass `-p:HarmonyTestResultsDirectory=<dir>`. Do not use `--results-directory`: `tests/Directory.Build.props` already passes it, so a second one fails with exit code 5 and runs no tests. The test command does not run the Docker-based integration tests (the two below) and needs no Docker. It does run `tests/Harmony.Integrations.SourceControl.IntegrationTests`, which hosts SourceControl in memory with stand-ins and needs no Docker; run it alone when you change the GitHub webhook or SourceControl's startup.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` (needs Docker with Linux containers) - all tests pass. They run against throwaway SQL Server, PostgreSQL, MongoDB and Redis containers that Testcontainers starts and removes. Run when you change the data layer: repositories, `HarmonyContext` and other contexts, entity configurations or migrations; or the cache services in `Harmony.Caching`. Filter by requirement with `--filter-trait "Requirement=FR-010"`; no `--ignore-exit-code 8` is needed, because only this project runs. Always let the command build: do not pass `--no-build`. To see these tests in an IDE's test explorer, set the environment variable `HarmonyIntegrationTests=true`. CI runs them in the `Integration tests` job. A `_KnownIssue` test pins a known defect listed in `docs/roadmap.md`; a fix changes it on purpose.
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` (needs Docker with Linux containers) - all tests pass. They run `Harmony.Api`'s own startup in memory against a throwaway PostgreSQL container, with the broker and GitHub replaced by stand-ins, and check the authorization matrix. Run when you add or change a controller action, its attributes or the Api's startup. A new controller action fails these tests until it has a line in `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` that states its scope, and for a `resource` line its required access (`access=`). Filter by requirement with `--filter-trait "Requirement=FR-020"` (anonymous rule), `"Requirement=FR-030"` (non-member rule) or `"Requirement=FR-110"` to `"Requirement=FR-112"` (admin rule: plain user, all but the required permission, only the required permission). Board and workspace authorization (spec #27) uses `"Requirement=FR-201"` to `"Requirement=FR-260"`: for example `FR-220` (Observer rule), `FR-221` (public reader rule), `FR-205` (workspace insider rule), `FR-223` (Board Member rule), `FR-230` (workspace member rule) and `FR-214` (refused requests change nothing). No `--ignore-exit-code 8` is needed, because only this project runs. Always let the command build. The same opt-in and environment variable as the integration tests apply.
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit code 0 for the files you changed. The whole solution does not pass yet (1,017 whitespace diagnostics in 220 files); do not reformat files you did not change.
- Run: `dotnet run --project src/Aspire/Harmony.AppHost` (needs Docker running) - ready when the log shows `Distributed application started` and `https://localhost:7108/healthz/ready` (gateway) returns 200; the client is at https://localhost:7096. Each service has `/healthz/ready` on its launchSettings https port.

If a test fails, fix the code, not the test.

## Architecture

Clean architecture per service; dependencies point inwards (Domain <- Application <- Infrastructure/Persistence <- hosts).

- `src/Core/Harmony.Domain` - entities and enums; no dependencies.
- `src/Core/Harmony.Application` - CQRS commands/queries (Mediator), validation, contracts, gRPC protos, broker constants; depends on Domain and Shared.
- `src/Core/Harmony.Application.SourceControl` - source-control (GitHub) features; depends on Application.
- `src/Core/Harmony.Application.Automations` - the automation requests, which only Harmony.Automations handles; kept out of Application so the Api's dispatcher does not see them; depends on Application.
- `src/Shared/Harmony.Shared` - constants, localization and helpers shared by server and client; no project dependencies.
- `src/Infrastructure/Harmony.Persistence` - EF Core `HarmonyContext`, ASP.NET Identity, JWT; depends on Application and Domain.
- `src/Infrastructure/Harmony.Persistence.Migrations.SqlServer` / `.PostgreSql` - EF Core migrations per provider; depend on Persistence.
- `src/Infrastructure/Harmony.Infrastructure` - repositories (EF Core, Dapper, MongoDB), Algolia search, gRPC clients; depends on Application and Persistence.
- `src/Infrastructure/Harmony.Messaging` - RabbitMQ publisher and health check; depends on Application.
- `src/Infrastructure/Harmony.Caching` - EasyCaching (in-memory or Redis); depends on Application.
- `src/Infrastructure/Harmony.Logging` - Serilog setup with optional Elasticsearch sink; no project dependencies.
- `src/Services/Harmony.Api` - core REST + gRPC API, owns the Harmony database; references Application and all Infrastructure projects.
- `src/Services/Harmony.Automations` - automation rules (MongoDB) and Hangfire jobs, consumes broker events.
- `src/Services/Harmony.Notifications` - email (Brevo) and search-index notifications via Hangfire, consumes broker events.
- `src/Services/Harmony.SignalR` - real-time push hub with Redis backplane, consumes broker events.
- `src/Integrations/Harmony.Integrations.SourceControl` - GitHub webhooks and source-control activity (MongoDB), gRPC server.
- `src/ApiGateways/Harmony.ApiGateway` - Ocelot gateway: `/core`, `/automations`, `/sourcecontrol`, `/signalRHub`.
- `src/Web/Harmony.Client` (+ `Harmony.Client.Infrastructure`) - Blazor WebAssembly UI (MudBlazor); talks only to the gateway.
- `src/Aspire/Harmony.AppHost` / `Harmony.ServiceDefaults` - local orchestration and shared OpenTelemetry, health and resilience defaults.
- `.k8s/`, `docker-compose*.yml` - container and Kubernetes deployment.

How the system works today: [docs/architecture/overview.md](docs/architecture/overview.md). Decisions and their reasons: [docs/adr/](docs/adr/).

## Standards

The organization's .NET standards (`dotnet-instructions`) are not installed in this repository yet: there is no `.dotnet-instructions.lock.json`, `.github/instructions/` or `.claude/rules/`. Until they are, follow the conventions of the surrounding code.

## How we work

This repository follows the AI-native .NET SDLC (`docs/dotnet-sdlc.md`, kept locally and git-ignored). Work items are GitHub issues, not Azure DevOps.

- Backlog: [docs/roadmap.md](docs/roadmap.md). When you start an item, open a GitHub issue and fill in the item's Issue and Status columns in the same pull request.
- Feature work lives in `docs/features/<issue>-<slug>/`: `intent.md`, then `spec.md`, then `plan.md`. Use `/sdlc-intent`, `/sdlc-spec`, `/sdlc-plan`, `/sdlc-implement`, `/sdlc-verify`, `/sdlc-review`, `/sdlc-pr`.
- Do not change code under `src/` or `tests/` for a feature until its `plan.md` has `status: approved`.
- Keep `plan.md` in sync: tick tasks and log deviations in the same commit as the code.
- Tag every test with the requirement it proves: `[Trait("Requirement", "FR-001")]`. A Track S bug fix has no spec, so its reproduction test carries the issue instead: `[Trait("Bug", "11")]` ([ADR](docs/adr/2026-11-26-test-traceability-tags.md)).
- Commits follow Conventional Commits with the issue in the footer: `Refs #<id>` (a footer line starting with `#` is dropped by git as a comment). PR titles start with `#<id>`; PR bodies say `Fixes #<id>`.
- Branches follow GitFlow: `feature/<id>-<slug>` and `bugfix/<id>-<slug>` from `develop`, `hotfix/<id>-<slug>` from `main`. Never push to `main` or `develop` directly.

## Things agents get wrong

<!-- When an agent makes the same mistake twice, add a one-line rule here. Keep this file under one page. -->

- A requirement proven by an existing test needs that test to carry its ID too: add a second `[Trait("Requirement", "<ID>")]`. Naming the test in the plan's Coverage table is not traceability.
