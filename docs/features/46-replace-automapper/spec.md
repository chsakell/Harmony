---
id: 46
title: Replace AutoMapper and MediatR
artifact: spec
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-04
created: 2026-12-04
intent: ./intent.md
---

# Spec: Replace AutoMapper and MediatR

## Summary

Harmony replaces AutoMapper 14.0.0 with Mapperly and MediatR 12.5.0 with Mediator (martinothamar/Mediator). Both replacements are open source and generate their code at build time. The change removes the three high-severity advisories and the 90 NU1903 build warnings. It also leaves no dependency stuck at its last open-source release. Users see nothing different: every mapping produces the same output, and every request reaches the same handler after the same authorization step. The work ships as two pull requests under #46: first the mapper (US1), then the dispatcher (US2). The problem and its business case are in [intent.md](./intent.md).

Requirement IDs start at 401 so that their test traits do not collide with IDs already used in the same test projects: #5 and #19 (`FR-0xx`), #25 (`FR-1xx`), #27 (`FR-2xx`) and #44 (`FR-3xx`).

**Terms used in this spec**

- **R-01:** roadmap item R-01, the test foundation (#5, [spec](../5-test-foundation/spec.md)). It added the mapping tests in `tests/Harmony.Application.UnitTests/Mapping`.
- **Mapping:** one conversion from a source type to a destination type that exists today as an AutoMapper `CreateMap` (41 in 8 profiles), plus each reverse direction declared with `ReverseMap` (6).
- **Mapping in use:** a mapping that production code under `src/` calls, directly or as part of another mapping. Mappings not in use are deleted, not ported (Design).
- **Flattened member:** a destination member filled from a member of a nested source object. For example, `CardDto.BoardList` is filled from `Card.BoardList.Title`.
- **Baseline unmapped members:** the destination members listed in `tests/Harmony.Application.UnitTests/Mapping/UnmappedMemberBaseline.cs` on 2026-12-04. AutoMapper leaves them at their default value today. There are 28: 3 belong to the unused `CardDto → CardCreatedMessage` mapping, which is deleted, leaving **25**. *Note (chsakell, 2026-12-04, plan):* the plan found 3 more mappings not in use that hold 4 baseline members: `UserResponse → UserWorkspaceResponse`, `Card → GetBacklogItemResponse` and `CardActivity → CardActivityDto`. They are deleted too, which leaves **21** (listed in plan.md, Decisions). `CardLabel → LabelDto` is not in use either, but it stays because an R-01 test pins it.
- **Unmapped-member guard:** R-01's `UnmappedMemberGuard`, the baseline above and the three tests in `UnmappedMemberGuardTests` (spec #5 `FR-016`, `FR-017`). They fail when a mapping's set of unmapped members changes.
- **The mapper:** the mapping code that replaces AutoMapper. It lives in the projects that declare mappings today: Application, Application.SourceControl, Infrastructure, Api, Automations and Client.Infrastructure. Notifications and the SourceControl host call Infrastructure's and Application.SourceControl's mappings but declare none.
- **Pre-change output:** the destination values AutoMapper 14.0.0 produces for a given source. A test records it on the US1 branch and is committed, passing, before AutoMapper is removed.
- **Request:** a command or query type that a handler answers. There are about 100: about 94 in Application and 6 in Application.SourceControl (2026-12-04). The plan records the exact count before US2 starts. *Note (chsakell, 2026-12-04, T12):* the count is 95 in Application. US2 moves the 5 automation request types to a new project, `Harmony.Application.Automations`, which leaves 90 in Application; FR-431 still counts all 95 (Flagged concern 8).
- **Sender:** code that sends a request: a controller, a gRPC service, a handler, `BoardService`, `CardService` or the workspace seeder.
- **The dispatcher:** the component that finds a request's handler, runs the pipeline steps and returns the handler's result to the sender. Today it is MediatR; after US2 it is Mediator.
- **Dispatching host:** a process that registers the dispatcher, and the handlers it runs.
  - **The Api:** about 90 Application handlers. It is the only host with the authorization step.
  - **The Automations service:** 5 handlers, whose request types are declared in Application. *Note (chsakell, 2026-12-04, T12):* the request types move to `Harmony.Application.Automations`, which only Automations and the client reference (Flagged concern 8).
  - **The SourceControl host** (`Harmony.Integrations.SourceControl`): the 6 Application.SourceControl handlers.
- **The authorization step:** the pipeline step from ADR [2026-11-30](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) that checks a declared request before its handler runs (`ResourceAuthorizationBehavior` today). It runs only in the Api, today and after this change.
- **Declared request, internal call, Observer, Member access:** as defined in spec [#27](../27-board-card-workspace-authorization/spec.md). A declared request states the access it requires. An internal call is a gRPC call from another Harmony service, which the step skips (#27 FR-215). Observer and Member are board roles.
- **Request scope:** the dependency-injection scope of one incoming HTTP or gRPC call, or of one background job or broker message.
- **The Harmony build:** `dotnet build Harmony.slnx` from the repository root (AGENTS.md).
- **Central package lists:** `src/Directory.Packages.props` and `tests/Directory.Packages.props`.
- **Code warnings:** build warnings other than NuGet audit warnings, as CI counts them against `WARNING_BASELINE` (585 on 2026-12-04).

## User stories

### US1 - Mapping without the vulnerable library (P1)

As a team that self-hosts Harmony, I want Harmony to stop shipping AutoMapper 14.0.0, so that I no longer run a dependency with three known high-severity denial-of-service advisories.

- **Why this priority:** it closes the advisory, which is the security problem in the intent. It is useful on its own, even if US2 never ships.
- **Independent test:** after the US1 pull request alone:
  - The Harmony build shows no NU1903 warning, and no project references AutoMapper.
  - Every pre-change output test (FR-404) and every existing test passes.
  - In the browser client, the card editor and the account page show the same data as before (NFR-405).

### US2 - Dispatching without a frozen library (P2)

As a Harmony maintainer, I want requests dispatched by a maintained open-source library, so that a flaw in the dispatcher can be fixed by an upgrade instead of a rewrite.

- **Why this priority:** MediatR has no advisory today; the risk is the future. It is also the larger and more sensitive change, because the authorization step runs in the dispatcher.
- **Independent test:** after the US2 pull request, no project references MediatR. The #27 authorization suite (`FR-201` to `FR-260`), the unit tests, the integration tests and the SourceControl host's tests all pass, with no expected value changed.

## Functional requirements

| ID | Requirement | Story |
|---|---|---|
| FR-401 | The Harmony build shall report no NU1903 audit warning for any project. <br>*Note (2026-12-04, review of #47):* FR-401 has no tagged test; its proof is the build output, as the plan's Coverage table states. Whether NU1903 appears depends on the live advisory database, which a test cannot read offline, and CI reports NuGet warnings without failing on them for the same reason (overview, Known issues). The exception to REVIEW.md's "every ID has a tagged test" was accepted by chsakell on 2026-12-04. | US1 |
| FR-402 | No project in the solution shall reference the AutoMapper package, and the central package lists shall contain no version of it. | US1 |
| FR-403 | The test projects shall not suppress the advisories GHSA-rvv3-g6hj-g44x, GHSA-6vhm-j9h7-f9gh and GHSA-gpwp-5797-mjff. | US1 |
| FR-404 | When a mapping in use converts a source whose members all hold distinct non-default values, the mapper shall produce the pre-change output for every destination member. | US1 |
| FR-405 | If a source collection member is null, then the mapper shall set the destination collection to an empty collection, as AutoMapper does today. | US1 |
| FR-406 | If the nested source object of a flattened member is null, then the mapper shall set that member to its pre-change output and shall not throw. The output is null, the type's default, or the substitute value a mapping rule gives, such as an empty string. | US1 |
| FR-407 | When a mapping converts a source, the mapper shall leave each of the 21 baseline unmapped members (25 before the 2026-12-04 note in Terms) of that mapping at its default value. | US1 |
| FR-408 | If a destination member of a mapping is neither filled from the source nor explicitly declared as not mapped, then the Harmony build shall fail with an error naming the destination type and the member. | US1 |
| FR-409 | If a mapping declares a member as not mapped and no such destination member exists, then the Harmony build shall fail with an error naming the member. | US1 |
| FR-420 | No project in the solution shall reference the MediatR package, and the central package lists shall contain no version of it. | US2 |
| FR-421 | When a sender sends a request, the dispatcher shall run the handler of that request type exactly once. | US2 |
| FR-422 | When the handler of a request returns, the dispatcher shall return the handler's result to the sender unchanged. | US2 |
| FR-423 | If a request type has no handler in the dispatching host that receives it, then the Harmony build or the unit test suite shall fail, naming the request type. | US2 |
| FR-424 | While a request is a declared request and the call is not internal, when it is sent in the Api, the dispatcher shall run the authorization step before the request's handler. | US2 |
| FR-425 | If the authorization step refuses a declared request, then the dispatcher shall not run the request's handler. | US2 |
| FR-426 | If the authorization step refuses a declared request, then the dispatcher shall pass the refusal exception (`AccessRefusedException`) to the sender unchanged. | US2 |
| FR-427 | While the handler of an allowed declared request is running, when that handler sends another request, the authorization step shall let the inner request through to its handler without asking for an access decision, as today (#27). | US2 |
| FR-428 | When two requests are handled in different request scopes, the dispatcher shall give each handler and each authorization step the services of its own request scope. | US2 |
| FR-429 | If a handler throws, then the dispatcher shall pass the same exception instance to the sender. | US2 |
| FR-430 | When a sender passes a cancellation token, the dispatcher shall pass the same token to the authorization step and to the handler. As today, the dispatcher does not itself throw for a cancelled token. | US2 |
| FR-431 | The fail-closed declaration check (#27 NFR-201) shall find, through the new dispatcher's request interface, exactly the request types that it found on `develop` before US2. | US2 |

### Acceptance scenarios

- **FR-401** - Given a clean clone of the US1 branch, when the Harmony build runs, then its output contains no `NU1903` line and ends with `0 Error(s)`.
- **FR-402** - Given the US1 branch, when the project files and the central package lists are searched for `AutoMapper`, then there is no package reference and no package version.
- **FR-403** - Given the US1 branch, when `tests/Directory.Build.props` is read, then it has no `NuGetAuditSuppress` entry for the three advisories. The test projects still build with warnings as errors.
- **FR-404** - Given a pre-change output test for each mapping in use, when the test runs against the mapper, then every destination value matches, with no change to the test's expected values. Each test fills every source member with a distinct value and was committed passing against AutoMapper. The existing R-01 `WorkspaceProfileMappingTests` count as these tests for the mappings they cover.
- **FR-405** - Given a `Card` whose `Labels` collection is null, when it is mapped to `CardDto`, then `CardDto.Labels` is an empty collection, not null. A test covers every collection member of every mapping in use.
- **FR-406** - Given a `Card` with no `BoardList`, when it is mapped to `CardDto`, then `BoardList` is an empty string and `Completed` is null. This is what the existing R-01 test `Map_CardWithoutBoardList_SetsBoardListEmptyAndCompletedNull` expects. A test covers every flattened member of every mapping in use.
- **FR-407** - Given a `UserCard` mapped to `CardMemberDto`, when the mapping runs, then `FirstName`, `LastName`, `UserName` and `ProfilePicture` keep their default values. Tests cover all 21 members (see the note in Terms).
- **FR-408** - Given a mapper with a destination member that is neither mapped nor declared as not mapped, when it is compiled with the repository's mapper settings, then compilation fails with an error that names the destination type and the member.
- **FR-409** - Given a mapper that declares a non-existent member as not mapped, when it is compiled with the repository's mapper settings, then compilation fails with an error naming that member.
- **FR-420** - Given the US2 branch, when the project files and the central package lists are searched for `MediatR`, then there is no package reference and no package version.
- **FR-421** - Given a test request whose handler counts its calls, when the request is sent once, then the count is 1. The test runs in each dispatching host's registration: the Api, Automations and the SourceControl host.
- **FR-422** - Given a handler that returns a known result object, when its request is sent, then the sender receives that same object. Also, given the Api in the test host, every authorization-matrix row returns the same status and body shape as on `develop` (the existing suite, unchanged).
- **FR-423** - Given a request type with no handler in the host that receives it, when the build or the unit tests run, then they fail and name the type. The 5 automation request types declared in Application but handled by the Automations service do not fail the Api (Flagged concern 8). *Note (chsakell, 2026-12-04, T12):* once the 5 types move to `Harmony.Application.Automations`, the Api no longer sees them, so the exception is gone. In each dispatching host (the Api, Automations and the SourceControl host), the generator's missing-handler warning becomes a build error, and the host's registration test names any request type without a handler.
- **FR-424** - Given a Member on a board, when they send a declared request for that board, then the authorization step records an Allowed decision before the handler runs. A dispatcher-level test checks the order. The existing #27 Api rows for Members and Observers pass.
- **FR-425** - Given a non-member, when they send a declared request for another user's board, then the handler is not called, and nothing is stored or published. This is the existing #27 `FR-214` suite, plus a dispatcher-level test with a handler that records calls.
- **FR-426** - Given a refused declared request, when it is sent through the dispatcher, then the sender catches an `AccessRefusedException` with the same code, user, request type and resource as the step created. In the Api, the response is 404 (hidden) or 403 (forbidden), as today.
- **FR-427** - Given a user allowed on a board, when a handler such as `CreateChildIssueCommandHandler` sends an inner declared request while handling theirs, then the inner handler runs and the access decision is requested once in total (the existing `ResourceAuthorizationBehaviorTests`).
- **FR-428** - Given two request scopes for two different users, when each scope sends the same request type, then each handler sees its own user's ID and its own database context instance.
- **FR-429** - Given a handler that throws a known exception, when its request is sent, then the sender catches that same exception instance.
- **FR-430** - Given a token from a `CancellationTokenSource`, when a request is sent with it, then the authorization step and the handler each receive that token. When the source is cancelled, the handler sees `IsCancellationRequested` as true.
- **FR-431** - Given the request types found on `develop` (the count recorded in `plan.md` before US2), when `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` runs on the US2 branch, then it finds that same count and passes, and the #27 `UndeclaredRequests` list is unchanged. *Note (chsakell, 2026-12-04, T12):* the 95 types are now in two assemblies, Application (90) and `Harmony.Application.Automations` (5). The check reads both, finds the same 95 names, and `UndeclaredRequests` is unchanged.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-401 | Licence | Every package added has an OSI-approved licence: `Riok.Mapperly` (Apache-2.0, a licence expression), and `Mediator.Abstractions` and `Mediator.SourceGenerator` (MIT). Mediator ships its licence as a file in the package. The file's text is the MIT licence, the same as the `LICENSE` of martinothamar/Mediator on GitHub (checked 2026-12-04). Its acceptance is Flagged concern 4. |
| NFR-402 | Versions | Each added package is a stable release (no `-preview`, `-rc` or `-next` suffix), pinned in the central package lists: `Riok.Mapperly` 4.3.1 and `Mediator.*` 3.0.2, the latest stable releases on 2026-12-04. |
| NFR-403 | Build quality | After each pull request, NuGet audit warnings in the Harmony build are 0. Code warnings are at most the CI `WARNING_BASELINE` (585). Neither the mapper's nor the dispatcher's diagnostics add a warning. If code warnings fall, `WARNING_BASELINE` is lowered to the new count in the same pull request. |
| NFR-404 | Test safety | No existing test is skipped, and no expected value changes. The only exception is the three unmapped-member guard tests, retired under Flagged concern 1. Test edits are limited to: type and namespace changes in stand-ins (substitutes of the dispatcher, `RecordingMediator`, the `IBaseRequest` filter), how the mapper is constructed, and `Task` to `ValueTask` return types. The number of passing tests in each test project is not lower than on `develop`, apart from the three retired. <br>*Note (chsakell, 2026-12-04, T12):* two more test edits are allowed. `RequestDeclarationTests` reads request types from Application and `Harmony.Application.Automations` (FR-431). `Harmony.Application.UnitTests.csproj` references the new project, so that `UndeclaredRequests` still compiles. No expected value changes. |
| NFR-405 | Browser client | The client's published WebAssembly output (`dotnet publish src/Web/Harmony.Client`) contains no `AutoMapper.dll` and no `MediatR.dll`. Run the app on the Development seed data (`dotnet run --project src/Aspire/Harmony.AppHost`) and sign in as the seeded administrator. Opening a seeded card, adding a checklist item to it and opening the account page show the same values as on `develop`. The browser console shows no error that `develop` does not show. <br>*Note (chsakell, 2026-12-04, implementation):* the published client ships assemblies as `.wasm` files, not `.dll`, so the check looks for any `AutoMapper` or `MediatR` file (plan, Deviations log, T10). |
| NFR-406 | Security | Handlers and the authorization step have the lifetime of the request scope (FR-428). No handler or pipeline step is registered as a singleton. On the US2 branch, the Api tests (`FR-020`, `FR-030`, `FR-110` to `FR-112`, `FR-201` to `FR-260`) and the SourceControl host's webhook tests pass. |
| NFR-407 | Independence | After the US1 pull request merges and before US2 starts, `develop` passes every command in AGENTS.md: build, test, integration tests, Api tests and the format check of changed files. The same holds after US2. |
| NFR-408 | Observability | A refused request writes the same Information log entry as today (#27 NFR-206: user ID, request type, resource kind and ID, required access and status). The existing Api test tagged `NFR-206` passes unchanged. |
| NFR-409 | Traceability | Every new or rewritten test carries `[Trait("Requirement", "FR-4xx")]` for the requirement it proves. Existing tests keep their trait. |
| NFR-410 | Documentation | PR 1 adds the new ADR (Decision record) and lists it in the ADR index and the overview's decision index. Each pull request also updates the documents its change makes untrue. <br>- **`AGENTS.md`:** the build warning counts (675 / 585 / 90), and "MediatR" in the architecture map. <br>- **`docs/architecture/overview.md`:** the layer table, the Known issues entry for the vulnerable package, the warning counts and the R-01 test description. <br>- **The ADRs:** the testing-strategy ADR's guard note and the 2026-11-30 ADR's wording (Decision record). <br>- **`tests/Directory.Build.props`:** its comment. <br>- **`docs/roadmap.md`:** R-14's status, and the known-defect line for the unused mapping. <br>- **harmony-docs:** `overview/technology.md`. <br>*Note (chsakell, 2026-12-04, T12):* `AGENTS.md`'s architecture map and the overview's layer table also list `Harmony.Application.Automations`. In the overview, it is added to the dependencies of Automations and the client. |

> **Note (2026-12-04, review of #47):** NFR-401 and NFR-402 have tagged tests in `PackageReferenceTests` (the licence expression in the package's nuspec, and one stable pin in the central package list). NFR-403 to NFR-405, NFR-407 and NFR-410 are proven by the evidence the plan's Coverage table names (build counts, pass counts per project, the publish and browser checks, the AGENTS.md commands, the document review), recorded in the pull request's Verification evidence, not by tagged tests. NFR-409 is enforced by `RequirementTagGuardTests` (FR-005 of spec #5) in each test project. This exception to REVIEW.md was accepted by chsakell on 2026-12-04, together with FR-401's.

## Design

### Components affected

See [overview.md](../../architecture/overview.md) for the layers.

| Component | US1 (mapper) | US2 (dispatcher) |
|---|---|---|
| `Core/Harmony.Application` | `WorkspaceProfile`'s mappings move to compile-time mappers. Its consumers (66 files) call them instead of `IMapper`. | About 94 request types and about 90 handlers move to Mediator's interfaces, as does the authorization step. It also holds the 5 automation request types. `AddApplicationLayer` stops registering either library. |
| `Core/Harmony.Application.SourceControl` | `SourceControlProfile` becomes a mapper. | 6 request types and their handlers. |
| `Infrastructure/Harmony.Infrastructure` | `UserProfile`, `RoleProfile` and `RoleClaimProfile` become mappers. | `BoardService`, `CardService` and the workspace seeder send requests through Mediator's sender. |
| `Infrastructure/Harmony.Persistence` | Drops its AutoMapper package reference. No code in it uses AutoMapper. | - |
| `Services/Harmony.Api` | Its `AutomationProfile` (gRPC template message to DTO) becomes a mapper. <br>*Note (chsakell, 2026-12-04, implementation):* it was registered, but nothing in the Api mapped with it, so it was deleted, not ported (plan, Deviations log, T6). The Api declares no mapper. | Registers the dispatcher for the Application handlers, with the authorization step as the only pipeline step. |
| `Services/Harmony.Automations` | Its `AutomationProfile` becomes a mapper. | Registers its own dispatcher for its 5 handlers, with no pipeline step, as today. |
| `Services/Harmony.Notifications` | Calls Infrastructure's user mappings. Its registration changes. | Not involved. |
| `Integrations/Harmony.Integrations.SourceControl` (the SourceControl host) | Calls `SourceControlProfile`'s mappings. Its registration changes. | Registers its own dispatcher for the 6 SourceControl handlers, with no pipeline step, as today. |
| `Web/Harmony.Client(.Infrastructure)` | `ClientProfile` (5 mappings) becomes a mapper. The client stops scanning all loaded assemblies for profiles. | It ships only Mediator's abstractions, through `Harmony.Application`. It runs no dispatcher. |

> *Note (chsakell, 2026-12-04, T12):* US2 adds `Core/Harmony.Application.Automations`. It holds the 5 automation request types, with their names and namespaces unchanged, and depends on Application. Automations and Client.Infrastructure reference it, but the Api does not. So the Application row's "It also holds the 5 automation request types" no longer holds. The reason is in Flagged concern 8.

**Mapper shape (decision for the ADR).** Each AutoMapper profile becomes a Mapperly mapper in the same project, so dependencies keep pointing inward.
- Mappings declare their custom rules explicitly. These are the 22 `ForMember`/`MapFrom` rules: counts, the files URL and the board taken from the issue type or the list.
- Each of the 21 baseline unmapped members (see the note in Terms) is declared as not mapped, so they become visible in code.
- The repository's mapper settings make an unmapped destination member an error (FR-408, FR-409). AutoMapper ignores source members that no destination uses, so the mapper must too. Otherwise each one adds a warning and breaks NFR-403.
- Whether the mappers are static or injected is a plan decision. No profile needs a service today.

**Mappings called by nothing.** `CardDto → CardCreatedMessage` is never called (roadmap, known defects found by R-01), so it is deleted, not ported, and its 3 baseline entries go with it. Any other mapping, or reverse direction, that the plan finds unused is deleted the same way. It is listed in the plan's deviations log.

**Dispatcher shape (decision for the ADR).** Request and handler types keep their names and namespaces, so the authorization matrix, `UndeclaredRequests` and log entries still match.
- Each dispatching host registers the dispatcher once, with the request-scope lifetime (NFR-406). Only the Api adds the authorization step, as today.
- Handlers return `ValueTask` instead of `Task`. That is the only signature change.
- A request with no handler in its host becomes a build or unit-test failure (FR-423). Today it is an exception at run time.

### API contract

No change. Every REST endpoint, gRPC method and response body keeps its shape. The existing Api tests prove the status codes and bodies (FR-422).

### Data model

No change. No entity, column, migration or stored document changes.

### Events and integrations

No change to broker messages, routing keys or gRPC contracts. The unused `CardDto → CardCreatedMessage` mapping is deleted. Both handlers still build the message directly, as today.

### UX notes

Not applicable. The client shows the same data. NFR-405 is the check in the browser.

### Decision record

A new ADR, `docs/adr/2026-12-04-source-generated-mapping-and-dispatch.md`, written with `/sdlc-adr` and shipped in PR 1, records:
- Mapperly and Mediator as the choices, with the alternatives the owner did not take: hand-written mapping, Mapster, an in-house dispatcher and Wolverine.
- The open-source-only licence rule and Mediator's licence-file check (Flagged concern 4).
- The settings: unmapped members are errors, a missing handler fails, and handlers live for one request scope.
- When to revisit: see Open questions.

It amends the wording of ADR [2026-11-30](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) ("the MediatR request pipeline" becomes "the request dispatcher's pipeline") without changing that decision. It closes the [testing-strategy ADR](../../adr/2026-11-26-testing-strategy.md) note that the unmapped-member guard "will be removed or replaced by R-14".

## Standards and policies applied

- **No organization `dotnet-instructions` are installed** (AGENTS.md, Standards). The spec follows the surrounding code's conventions: clean-architecture layering, central package management, warnings-as-errors in test projects.
- **AGENTS.md, Commands:** every command must pass after each PR (NFR-407). The warning baseline must not grow (NFR-403). Do not reformat files that were not changed.
- **Testing-strategy ADR:** OSI licences only (NFR-401). The AutoMapper-specific guard is replaced (Flagged concern 1).
- **Test-traceability ADR:** `FR-4xx` traits (NFR-409).
- **Board and workspace authorization ADR and spec #27:** the authorization step's behaviour, its position, its host and its fail-closed check are preserved (FR-424 to FR-431, NFR-406, NFR-408).
- **AGENTS.md, "If a test fails, fix the code, not the test":** test changes are limited as NFR-404 states (Flagged concern 2).
- **harmony-docs rule (doc-affecting changes update the GitBook):** the technology page is updated (NFR-410).

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | The unmapped-member guard reads AutoMapper's configuration, so it cannot survive the removal. AGENTS.md says never delete a test, and the intent says the R-01 tests must not be weakened. The replacement is stronger: FR-408 and FR-409 make the same checks build errors, and FR-407 tests the 21 members (see the note in Terms). The testing-strategy ADR already anticipates it. | chsakell | Accepted as proposed (chsakell, 2026-12-04): retire the guard's three tests once FR-407 to FR-409 are proven |
| 2 | Moving to Mediator changes the type of the dispatcher stand-ins and the handlers' return type in 9 test files. Examples: `Substitute.For<IMediator>()`, `RecordingMediator`, the `IBaseRequest` filter in `RequestDeclarationTests`. Under the "fix the code, not the test" rule this needs an explicit allowance. | chsakell | Accepted as proposed (chsakell, 2026-12-04): allow the edits listed in NFR-404, with no expected value changed |
| 3 | Mediator registers handlers as singletons by default. A singleton handler would keep the first caller's database context and current user, and so leak data between users. | chsakell (tech lead) | resolved in spec: request-scope lifetime required (FR-428, NFR-406), with a test |
| 4 | Mediator's NuGet package declares its licence as a file, not a licence expression. The testing-strategy ADR rejected another package partly for that reason. Here the file is the MIT text. | chsakell | Accepted as proposed (chsakell, 2026-12-04): accept, and record the check in the new ADR |
| 5 | US2 changes the path every authorized request takes (ADR 2026-11-30). | chsakell | open: suggest `sdlc:high-risk`, so the tech lead approves every gate |
| 6 | AutoMapper and Mapperly differ on null source collections and null nested objects. A silent difference would change JSON (`[]` to `null`) or throw where a default is returned today. No mapping targets a gRPC message (checked 2026-12-04), so getter-only repeated fields are not involved. | chsakell | resolved in spec: FR-405 and FR-406 pin today's behaviour, with tests |
| 7 | The intent was approved before MediatR moved into scope. It is back at `status: draft` and needs the `sdlc:intent-approved` label removed and added again. | chsakell (product owner) | open |
| 8 | The 5 automation request types are declared in Application, which the Api's dispatcher covers, but they are handled only by the Automations service. Build-time handler detection over Application would therefore report them as missing in the Api. | chsakell (tech lead) | open: the plan chooses between moving the 5 types next to their handlers and keeping them in Application with the check scoped per host (a unit test instead of a build error). FR-423 allows either. **Resolved in plan (2026-12-04):** the 5 types stay in Application, because moving them would break FR-431. The Api suppresses the generator's missing-handler warning for them, and a registration test proves FR-423 there. <br>**Revised after T12 (chsakell, 2026-12-04):** the T12 spike showed two things about Mediator 3.0.2. It generates handlers only for request types in the assemblies a host scans, and it has no per-type filter. <br>- If Automations scans only its own assembly, the 5 requests have no handler at run time, and the build gives no warning. <br>- If it scans Application too, it also registers Application's 90 handlers. Automations does not register their repositories, so startup validation fails in Development. <br>So the 5 types move, with their names and namespaces, to a new project, `Harmony.Application.Automations`, which Automations and the client reference. Each host then scans only its own requests. The missing-handler warning is an error in all three hosts, and the Api needs no suppression. FR-431 still finds the 95 types, because the check reads both assemblies (see the notes on FR-431 and NFR-404). |

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| Should the R-01 mapping tests be rewritten against the new mapper, while still guarding unmapped members? | Yes. The existing `WorkspaceProfileMappingTests` (spec #5 `FR-015`) keep their inputs and expected values, call the new mapper, and gain the `FR-404` trait. The unmapped-member guard becomes a build error (FR-408, FR-409) plus a test of the 21 members (FR-407, see the note in Terms), and its three tests retire, subject to Flagged concern 1. Source: testing-strategy ADR, line 65. | chsakell |
| Should harmony-docs' technology page change? | Assumed: yes. US1 adds Mapperly to the Patterns table, and US2 changes "CQRS MediatR" to "CQRS Mediator" (NFR-410). | chsakell |
| Should the ADR record a trigger for revisiting the choices? | Assumed: yes. Revisit if either library goes 12 months without a release, moves to a non-OSI licence, or gets an advisory with no fixed open-source release. | chsakell |

## Out of scope

- New dispatcher features: in-process notifications, streaming requests, more pipeline steps.
- Adding the authorization step to Automations or the SourceControl host. Their authentication is R-10.
- Fixing defects that the mappings or handlers expose, except deleting mappings that are never called.
- Splitting `IRequest` into separate command and query types.
- Reducing the remaining code warnings, or the 1,017 formatting diagnostics in files this change does not touch.
- Any change to API, broker or gRPC contracts, the database, or anything users see.

## Rollout

- **Two pull requests under #46.**
  - **PR 1 (#47):** carries `intent.md`, this spec, `plan.md`, the ADR and US1. It ends with `Refs #46`.
    - *Note (chsakell, 2026-12-04, implementation):* PR 1 also fixes #48, at the owner's request: the Api did not start without a `Files` folder. It is outside this spec and logged in the plan's Deviations log; the PR body adds `Fixes #48`.
  - **PR 2:** a branch from `develop` after PR 1 merges, carrying US2. Its body says `Fixes #46`. It reuses the approved spec and plan, and adds the plan's US2 ticks and deviations.
- **No feature flag, migration or backfill.** The change is internal and proven by tests. Rolling back means reverting the PR, and each PR can be reverted alone.
- **Release notes:** "Replaced AutoMapper (security advisories) and MediatR with open-source, source-generated libraries; no change in behaviour." harmony-docs gets the technology page update (NFR-410).
- **The roadmap's R-14 row** is set to `done` when PR 2 merges.
