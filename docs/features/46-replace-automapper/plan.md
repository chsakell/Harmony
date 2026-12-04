---
id: 46
title: Replace AutoMapper and MediatR
artifact: plan
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-04
created: 2026-12-04
spec: ./spec.md
---

# Plan: Replace AutoMapper and MediatR

## Approach

Each AutoMapper profile becomes a static Mapperly mapper in the same project, so dependencies still point inwards.

- Handlers, services and Razor components call the mapper methods directly. `IMapper` leaves the DI container and 66 constructors.
- The 22 `MapFrom` rules become explicit `[MapPropertyFromSource]` or `[MapProperty]` rules. Each uses a small static method that copies AutoMapper's null tolerance.
- The 21 baseline unmapped members in use become `[MapperIgnoreTarget]` lines.
- Repository-wide settings make an unmapped target member, or an ignore that names a missing member, a build error.

Before AutoMapper is touched, characterization tests record AutoMapper's actual output for every mapping in use and are committed green. The port then has to keep them green through a one-file test adapter. Mediator replaces MediatR the same way:

- Request and handler types keep their names and namespaces.
- Handlers return `ValueTask`.
- Each dispatching host has exactly one `AddMediator` call, with scoped lifetime.
- Only the Api registers `ResourceAuthorizationBehavior` as its single pipeline step ([ADR 2026-11-30](../../adr/2026-11-30-board-and-workspace-membership-authorization.md)).

The new ADR `2026-12-04-source-generated-mapping-and-dispatch.md` records both choices. Delivery is two PRs: US1 (T1-T11) in #47 and US2 (T12-T19) in a second PR. See [testing-strategy ADR](../../adr/2026-11-26-testing-strategy.md) and [traceability ADR](../../adr/2026-11-26-test-traceability-tags.md).

### Inventory (develop, 2026-12-04)

- **Mappings:**
  - 8 profiles, 41 `CreateMap`, 6 `ReverseMap`: 47 directions.
  - 72 `Map<T>` calls in 48 files, plus 29 files that inject `IMapper` and never call it. No `ProjectTo`, no `Map(src, dest)`, no resolvers or converters.
  - **36 directions are ported. 11 are deleted** (listed in the Deviations log at T4-T7).
- **Requests:**
  - **95 request types in `Harmony.Application`** (the FR-431 baseline: 80 declared, 15 in `UndeclaredRequests`) and **6 in `Harmony.Application.SourceControl`**.
  - **101 handlers:** 90 Application, 6 SourceControl, 5 Automations.
  - 34 sender files with 119 `Send` calls. No notifications, streams, pre- or post-processors, `Unit` or `Send(object)`.
- **Registrations:**
  - AutoMapper: 5 live calls (Application, Infrastructure, Api, SourceControl host, Automations), 2 dead ones (`AddApplicationServices` in Automations and Notifications, never called) and the client's all-assemblies scan.
  - MediatR: 4 calls (Application `AddApplicationLayer`, Api `Program.cs:78`, Automations, SourceControl host).

### Decisions on the spec's open points

| Point | Decision |
|---|---|
| **Static or injected mappers** | **Static:** `[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)] public static partial class XMapper`. No profile needs a service, and static mappers remove `IMapper` from DI and constructors. Tests call the real mapper. `Substitute.For<IMapper>()` in `MoveCardCommandHandlerTests` and `UpdateCardTitleCommandHandlerTests` goes away. This is a change to "how the mapper is constructed", which NFR-404 allows. |
| **Mapper per profile** | `WorkspaceProfile` → `Harmony.Application/Mappings/Management/ManagementMapper.cs`. `SourceControlProfile` → `Harmony.Application.SourceControl/Mappings/SourceControlMapper.cs`. `UserProfile`, `RoleProfile`, `RoleClaimProfile` → `UserMapper`, `RoleMapper`, `RoleClaimMapper` (Infrastructure `Mappings/`). Automations `AutomationProfile` → `AutomationMapper`. `ClientProfile` → `ClientMapper`. The Api `AutomationProfile` is deleted, because its only map is unused. |
| **Unused mappings** (engineer, 2026-12-04) | These 11 are deleted, not ported: `WorkspaceDto→Workspace`, `BoardDto→Board`, `UserResponse→UserWorkspaceResponse`, `Card→GetBacklogItemResponse`, `CardDto→CardCreatedMessage`, `CardActivity→CardActivityDto`, `RoleClaimResponse→HarmonyRoleClaim`, `HarmonyRoleClaim→RoleClaimRequest`, `RoleResponse→HarmonyRole`, `UserResponse→HarmonyUser`, and the Api's `AutomationTemplateProto→AutomationTemplateDto`. `CardLabel→LabelDto` is unused in `src/`, but R-01's `Map_CardLabelToLabelDto_TakesLabelTitle` pins it, so it is **ported**. |
| **FR-407 count** | Removing the unused maps also removes 7 baseline entries: `IsMember`, `BoardKey` and `SerialKey` of the backlog item, the 3 `CardCreatedMessage` members, and `Actor`. That leaves **21**: <br>- `GetBoardResponse`: `ActiveSprints`, `SelectedSprint` <br>- `BoardListDto`: `TitleEditing` <br>- `CardDto`: `BoardKey`, `IsUpdating`, `Hidden` <br>- `LoadCardResponse`: `IssueTypes`, `BoardLists` <br>- `Label→LabelDto`: `IsChecked` <br>- `CardLabel→LabelDto`: `Id`, `Colour`, `IsChecked` <br>- `CardMemberDto`: `FirstName`, `LastName`, `UserName`, `ProfilePicture` <br>- `LinkDetailsDto`: `SourceCardBoard`, `SourceCardSerialKey`, `TargetCardBoard`, `TargetCardTitle`, `TargetCardSerialKey` <br>A dated note in spec.md changes FR-407 and the Terms entry from 25 to 21. |
| **Mapper settings** (FR-408, FR-409) | Every `[Mapper]` sets `RequiredMappingStrategy.Target`, so unmapped *source* members are ignored as in AutoMapper (no RMG020). `src/Directory.Build.props` adds `<WarningsAsErrors>$(WarningsAsErrors);RMG012;RMG004;RMG021</WarningsAsErrors>`: unmapped target, ignored target not found, ignored source not found. `[MapProperty]` with a missing member is already an error (RMG005, RMG006, RMG070). No `.editorconfig` is added. Any other RMG warning that T1 or a later build shows is fixed, never suppressed (NFR-403). |
| **Custom rules** | The 22 `MapFrom` rules become `[MapPropertyFromSource(nameof(Dto.X), Use = nameof(Method))]` or `[MapProperty(..., Use = ...)]`, with private static methods. Each method returns what AutoMapper returns when a link in the chain is null: AutoMapper's `MapFrom` swallows null references and yields the member's default. Example: `CardDto.TotalItems` is 0 when `CheckLists` is null. `LoadCardResponse.BoardType` is the default when `BoardList` is null, and comes from `BoardList.Board` even when an `IssueType` is present (R-01 pins this). |
| **Null source collections** (FR-405) | AutoMapper maps a null collection to an empty one. Application, Application.SourceControl and Client.Infrastructure compile with `Nullable` disabled, so Mapperly would pass null through. Each collection element pair (for example `List<Card> → List<CardDto>`) gets a user-implemented method `src is null ? [] : [.. src.Select(Map)]`, which Mapperly uses for every member of that type pair. Top-level list methods called from handlers and services use the same null-safe methods. |
| **Cyclic graph** | `CardDto → SprintDto → BoardDto → BoardListDto → CardDto` is a cycle. AutoMapper switches on `PreserveReferences` for it, so `ManagementMapper` sets `UseReferenceHandling = true`. Output values and JSON stay the same, and a real cycle cannot overflow the stack. The `Riok.Mapperly` runtime assembly flows by default, because its default `PrivateAssets` keeps only the analyzers private. If T1 finds that reference handling does not work in a static mapper, `ManagementMapper` becomes a non-static class used through one `static readonly` instance, with the same call sites. |
| **Null single sources** | `GetSprintHandler:48`, `RoleClaimService:49`, `RoleService:138`, `UserService:169,176` can map null. Those mapper methods take and return nullable types and return null, as today. Infrastructure has nullable reference types enabled, so its signatures are `T? Map(S? s)`. |
| **Constructor-only and converted members** | `UpdateListsPositionsResponse` maps through its constructor, with the dictionary copied. `short → byte` (`EditableBoardListModel.Position`) uses an explicit cast. `Guid? → Guid` gives `Guid.Empty` for null. All are pinned by FR-404 tests. |
| **Client collections** | For same-type members (`Attachments`, `Members`, `Labels`, `Children`, `IssueTypes`, `BoardLists`, `Links`), AutoMapper creates a new list holding the same elements. `ClientMapper` keeps that with a shallow-copy method, so editing the card in the modal does not change the loaded response. The FR-404 test asserts `ShouldNotBeSameAs` on those lists. `EditableBoardListModel.Name` stays unfilled, as today (out of scope), and is declared ignored. |
| **Characterization adapter** (FR-404) | Each test project gets a `MapperUnderTest` static class, the only place a test touches the mapper. In T2 it wraps AutoMapper (`MappingConfigurationFactory`, or a local `MapperConfiguration` per project). In T4-T7 the same file switches to the Mapperly methods. No test body or expected value changes. |
| **Formatting** | `dotnet format --include <changed files>` has to pass for every file touched, and many touched files have old whitespace issues. Before a code task, a `style:` commit runs `dotnet format whitespace --include <that task's files>` with no other change, so the real diff stays readable. |
| **Mediator packages** | `Mediator.Abstractions` 3.0.2 replaces `MediatR` in `Harmony.Application.csproj`; the other projects get it transitively, and the client ships only the abstractions. `Mediator.SourceGenerator` 3.0.2 (`PrivateAssets="all"`) goes only into the outermost projects: Api, Automations, the SourceControl host, and `Harmony.Application.UnitTests` for the probe dispatcher (T13). |
| **AddMediator per host** | The generator reads the options at compile time, so each host calls `services.AddMediator(options => {...})` in its own project. `AddApplicationLayer` keeps the authorization services and stops registering a dispatcher. The common options are `ServiceLifetime = ServiceLifetime.Scoped` (FR-428, NFR-406; the default is Singleton, Flagged concern 3) and `GenerateTypesAsInternal = true`. <br>- **Api:** `Assemblies = [typeof(IResourceRequest)]`, `PipelineBehaviors = [typeof(ResourceAuthorizationBehavior<,>)]`. This replaces both `Program.cs:75-78` MediatR registrations. <br>- **Automations:** `Assemblies = [typeof(<Automations marker>)]`, inside `AddAutomationApplicationLayer`. <br>- **SourceControl host:** `Assemblies = [typeof(CreateBranchCommand)]`. <br>**Revised after T12 (chsakell, 2026-12-04):** `Assemblies` must name the assembly of the request types as well as that of the handlers. <br>- **Api:** `Assemblies = [typeof(IResourceRequest)]` still covers both, because after T12a Application holds only its own 90 requests. <br>- **Automations:** `Assemblies = [typeof(CreateAutomationCommand), typeof(CreateAutomationCommandHandler)]`, for `Harmony.Application.Automations` and Automations. <br>- **SourceControl host:** `typeof(CreateBranchCommand)` covers both, because its requests and handlers share Application.SourceControl. <br>Every host raises `MSG0005` (missing handler) to an error with `<WarningsAsErrors>$(WarningsAsErrors);MSG0005</WarningsAsErrors>` in its `.csproj`. |
| **Flagged concern 8** (5 automation requests) | **Revised after T12 (chsakell, 2026-12-04): they move to a new project, `src/Core/Harmony.Application.Automations`** (T12a), with their names, namespaces and folders (`Features/Automations/...`) unchanged. <br>- The project depends on Application, for `AutomationTemplateDto`, `IAutomationDto`, `Result` and Mediator's abstractions. Automations and Client.Infrastructure reference it; the Api, Infrastructure and the other hosts do not. <br>- `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` reads both assemblies, so FR-431 still finds the same 95 names, and `UndeclaredRequests` is unchanged (spec notes on FR-431 and NFR-404). <br>- `MSG0005` is an error in all three hosts, and the Api needs no `NoWarn`. <br>- Why: T12 showed that the original decision below cannot work (Deviations log, T12). <br>**Original decision (superseded):** **They stay in Application.** FR-431 requires the declaration check to find the same 95 types, with `UndeclaredRequests` unchanged, and moving them would break both. <br>- In the Api, the generator's missing-handler warning fires for exactly these 5. It is suppressed in `Harmony.Api.csproj` (`NoWarn`, ID confirmed in T12) with a comment, and FR-423 is proven by `DispatcherRegistrationTests` instead. <br>- The SourceControl host raises the same ID to an error (`WarningsAsErrors`). <br>- Automations does too, if T12 shows the generator checks messages that are handled by a scanned assembly; otherwise its registration test is the proof. FR-423 allows a build error or a unit test. |
| **Authorization step** | `ResourceAuthorizationBehavior<TMessage, TResponse> : IPipelineBehavior<TMessage, TResponse> where TMessage : IMessage`. Its `ValueTask<TResponse> Handle(TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken ct)` calls `next(message, ct)`, passing the token on (FR-430). The logic, `request.GetType().Name`, the scoped `ResourceAuthorizationContext` depth counter and `AccessRefusedException` do not change. |
| **Handlers and senders** | 101 handlers change `Task<T> Handle` to `ValueTask<T> Handle`, and `using MediatR` becomes `using Mediator`. The interface names `IRequest<T>`, `IRequestHandler<,>`, `IMediator` and `ISender` keep their names. <br>- If T12 shows generated code cannot reach internal handlers in another assembly, the 2 internal handlers there (`AdvancedSearchCommandHandler`, `GetCardBranchesHandler`) become public. <br>- Every `Send` must be awaited once. T14 greps for `Send(` results that are stored, awaited twice, or passed to `Task.WhenAll`. <br>- `GithubController` sends through an `IRequest<Result<bool>>` variable. Mediator's generated `Send<TResponse>(IRequest<TResponse>)` dispatches on the runtime type, and T13's SourceControl test proves it. <br>- `BoardService` and `DatabaseWorkspaceSeeder` inject a mediator they never use. Only the type changes (see Alternatives). |
| **Scoped handler reuse** | MediatR creates a new handler for each send (transient). With scoped lifetime, a handler instance is reused within one scope, for example `GetOrCreateRepositoryCommand` sent twice by `CreatePushCommandHandler`. `HandlerConventionsTests` fails if any handler has a non-readonly instance field (NFR-406). |
| **FR-431 baseline** | T12 writes the 95 type names that the `IBaseRequest` filter finds on develop to `docs/features/46-replace-automapper/request-types-develop.txt`. T14 compares them with the names found through Mediator's `IBaseRequest` on the US2 branch, and the diff must be empty. `RequestDeclarationTests` changes only the namespace of `IBaseRequest`, and, from T12a, reads the request types of Application and `Harmony.Application.Automations`. `RequestInventoryTests` reads the same two assemblies. |
| **High risk** (Flagged concern 5) | PR 2 gets `sdlc:high-risk`, so the tech lead approves its gates. |

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Directory.Packages.props` | modify | + `Riok.Mapperly` 4.3.1 (US1), + `Mediator.Abstractions`, `Mediator.SourceGenerator` 3.0.2 (US2); − `AutoMapper` (US1), − `MediatR` (US2); licence comment updated |
| `src/Directory.Build.props` | modify | `WarningsAsErrors` RMG012, RMG004, RMG021 |
| `src/Core/Harmony.Application/Harmony.Application.csproj` | modify | − AutoMapper + Riok.Mapperly (US1); − MediatR + Mediator.Abstractions (US2) |
| `src/Core/Harmony.Application/Mappings/Management/ManagementProfile.cs` → `ManagementMapper.cs` | delete / new | 26 directions ported (FR-404 to FR-407) |
| `src/Core/Harmony.Application/Features/**` (39 call-site + 27 injection-only handlers) | modify | Static mapper calls; drop `IMapper` (US1). `ValueTask`, `using Mediator` (US2, 90 handlers + 95 requests) |
| `src/Core/Harmony.Application/Extensions/ServiceCollectionExtensions.cs` | modify | − `AddAutoMapper` (US1), − `AddMediatR` (US2) |
| `src/Core/Harmony.Application/Authorization/ResourceAuthorizationBehavior.cs` | modify | Mediator pipeline interface, token passed on |
| `src/Core/Harmony.Application/Contracts/Services/Caching/CardSummaryService.cs` | modify | Unused `using MediatR` |
| `src/Core/Harmony.Application.SourceControl/Harmony.Application.SourceControl.csproj`, `Mappings/SourceControlProfile.cs` → `SourceControlMapper.cs` | modify, delete / new | 5 directions; package reference |
| `src/Core/Harmony.Application.SourceControl/Features/SourceControl/**` | modify | `GetCardBranchesHandler` mapper call (US1); 6 handlers (US2) |
| `src/Infrastructure/Harmony.Infrastructure/Harmony.Infrastructure.csproj`, `Mappings/{User,Role,RoleClaim}Profile.cs` → `*Mapper.cs` | modify, delete / new | 4 directions in use |
| `src/Infrastructure/Harmony.Infrastructure/Extensions/ServiceCollectionExtensions.cs` | modify | Delete `AddInfrastructureMappings` |
| `src/Infrastructure/Harmony.Infrastructure/Services/Identity/{RoleClaimService,RoleService,UserService}.cs` | modify | Mapper calls |
| `src/Infrastructure/Harmony.Infrastructure/Services/Management/{BoardService,SprintService}.cs` | modify | `ManagementMapper` calls (US1); mediator type (US2) |
| `src/Infrastructure/Harmony.Infrastructure/Services/Management/CardService.cs`, `Seed/DatabaseWorkspaceSeeder.cs` | modify | Mediator types (US2) |
| `src/Infrastructure/Harmony.Persistence/Harmony.Persistence.csproj` | modify | − unused AutoMapper reference |
| `src/Services/Harmony.Api/Program.cs` | modify | − `AddInfrastructureMappings`, − `AddAutoMapper` (US1); `AddMediator` with options (US2) |
| `src/Services/Harmony.Api/Mappings/AutomationProfile.cs` | delete | Unused |
| `src/Services/Harmony.Api/Harmony.Api.csproj` | modify | Source generator; `WarningsAsErrors` `MSG0005` (US2; was `NoWarn` before the T12 revision) |
| `src/Core/Harmony.Application.Automations/{Harmony.Application.Automations.csproj, Features/Automations/**}` | new | The 5 automation request types, moved from Application with `git mv` (T12a, Flagged concern 8) |
| `src/Core/Harmony.Application/Features/Automations/**` | delete (moved) | As above |
| `Harmony.slnx` | modify | + `Harmony.Application.Automations` (T12a) |
| `src/Services/Harmony.Automations/Harmony.Automations.csproj`, `src/Web/Harmony.Client.Infrastructure/Harmony.Client.Infrastructure.csproj` | modify | Reference `Harmony.Application.Automations` (T12a); Automations also gets the generator and `WarningsAsErrors` `MSG0005` (T14) |
| `src/Services/Harmony.Automations/Dockerfile`, `src/Web/Harmony.Client/Dockerfile` | modify | Copy the new `.csproj` before `dotnet restore` (T12a) |
| `tests/Harmony.Application.UnitTests/Harmony.Application.UnitTests.csproj`, `Dispatch/RequestHandlerPlacementTests.cs` | modify, new | Reference the new project, so `UndeclaredRequests` compiles (spec note on NFR-404); FR-423 placement test (T12a) |
| `src/Services/Harmony.Api/Controllers/**` (17 files), `Services/gRPC/UserCardService.cs` | modify | `using Mediator` (US2) |
| `src/Services/Harmony.Automations/Mappings/AutomationProfile.cs` → `AutomationMapper.cs`, `Program.cs`, `Features/Automations/**`, `Services/AutomationService.cs`, `Controllers/*`, `Extensions/ServiceCollectionExtensions.cs`, `.csproj` | modify / new / delete | Mapper (US1); dead `AddAutoMapper(typeof(UserProfile))` removed (US1, T6); 5 handlers and `AddMediator` (US2) |
| `src/Services/Harmony.Notifications/Extensions/ServiceCollectionExtensions.cs` | modify | Dead `AddAutoMapper(typeof(UserProfile))` removed |
| `src/Integrations/Harmony.Integrations.SourceControl/Program.cs`, `.csproj`, `Controllers/{Github,Activity}Controller.cs`, `Services/SourceControlService.cs` | modify | − `AddAutoMapper` (US1); `AddMediator`, generator, `WarningsAsErrors` (US2) |
| `src/Web/Harmony.Client.Infrastructure/Mappings/ClientProfile.cs` → `ClientMapper.cs`, `.csproj` | delete / new, modify | 5 directions |
| `src/Web/Harmony.Client/_Imports.razor`, `Extensions/WebAssemblyHostBuilderExtensions.cs`, `Pages/Identity/Account.razor.cs`, `Shared/Modals/EditCardModal.razor.cs` | modify | No `IMapper`; `ClientMapper` calls; no assembly scan |
| `tests/Directory.Build.props` | modify | − NuGetAuditSuppress block and its comment (FR-403) |
| `tests/Fixtures/MapperSettings/{MapperSettings.csproj, Directory.Build.props, FixtureMapper.cs}` | new | FR-408, FR-409 fixture; imports only `src/Directory.Build.props`; not in `Harmony.slnx` |
| `tests/Harmony.Application.UnitTests/Mapping/{MapperUnderTest, MappingSamples, ManagementMappingOutputTests, NullSourceMappingTests, UnmappedMemberTests, MapperSettingsTests}.cs` | new | FR-404 to FR-409 |
| `tests/Harmony.Application.UnitTests/Mapping/WorkspaceProfileMappingTests.cs` | modify | Uses `MapperUnderTest`; class gains `FR-404` trait; inputs and expectations unchanged |
| `tests/Harmony.Application.UnitTests/Mapping/{MappingConfigurationFactory, UnmappedMemberGuard, UnmappedMemberBaseline, UnmappedMemberGuardTests}.cs` | delete | Flagged concern 1 (accepted) |
| `tests/Harmony.Application.UnitTests/Features/Cards/{MoveCard,UpdateCardTitle}CommandHandlerTests.cs` | modify | No mapper constructor argument |
| `tests/Harmony.Application.UnitTests/Conventions/PackageReferenceTests.cs` | new | FR-402, FR-403, FR-420 |
| `tests/Harmony.Application.UnitTests/Dispatch/{ProbeRequests, DispatcherPipelineTests, HandlerConventionsTests, RequestInventoryTests}.cs`, `.csproj` | new / modify | FR-421 to FR-431 at dispatcher level, using the Api's settings; generator reference |
| `tests/Harmony.Application.UnitTests/Authorization/{RequestDeclarationTests, ResourceAuthorizationBehaviorTests}.cs` | modify | `IBaseRequest` namespace; `next` lambda shape (NFR-404) |
| `tests/Harmony.Infrastructure.UnitTests/Mapping/{MapperUnderTest, IdentityMappingOutputTests}.cs` | new | FR-404 (identity maps, null sources) |
| `tests/Harmony.Infrastructure.UnitTests/Services/Management/CardService*Tests.cs`, `tests/Harmony.Infrastructure.IntegrationTests/Harness/ServiceFactory.cs` | modify | No mapper (US1); Mediator substitute type (US2) |
| `tests/Harmony.Client.Infrastructure.UnitTests/Mapping/{MapperUnderTest, ClientMappingOutputTests}.cs` | new | FR-404, FR-405 |
| `tests/Harmony.Integrations.SourceControl.IntegrationTests/Mapping/{MapperUnderTest, SourceControlMappingOutputTests}.cs` | new | FR-404, FR-405 |
| `tests/Harmony.Integrations.SourceControl.IntegrationTests/Dispatch/SourceControlDispatchTests.cs` | new | FR-421, FR-423, NFR-406 with the real dispatcher |
| `tests/Harmony.Integrations.SourceControl.IntegrationTests/Harness/{RecordingMediator, SourceControlFactory}.cs`, `Webhooks/*.cs`, `.csproj` comment | modify | Mediator types (NFR-404) |
| `tests/Harmony.Automations.UnitTests/**` (new project: `.csproj`, `Conventions/RequirementTagGuardTests.cs`, `Mapping/AutomationMappingOutputTests.cs`, `Dispatch/AutomationsDispatchTests.cs`), `Harmony.slnx` | new / modify | FR-404 (US1); FR-421, FR-423, NFR-406 (US2). xUnit v3, NSubstitute, Shouldly; no new packages |
| `tests/Harmony.Api.IntegrationTests/Dispatch/DispatcherRegistrationTests.cs`, `Harness/HarmonyApiFactory.cs` | new / modify | FR-421, FR-423, NFR-406; the harness captures the `IServiceCollection` |
| `.github/workflows/ci.yml` | modify (if needed) | `WARNING_BASELINE` lowered if code warnings fall (NFR-403) |
| `docs/adr/2026-12-04-source-generated-mapping-and-dispatch.md` | new | Decision record (via `/sdlc-adr`) |
| `docs/adr/2026-11-26-testing-strategy.md`, `2026-11-30-board-and-workspace-membership-authorization.md` | modify | Guard note closed (US1); "the request dispatcher's pipeline" wording (US2) |
| `AGENTS.md`, `docs/architecture/overview.md`, `docs/roadmap.md`, `docs/features/46-replace-automapper/{spec.md, plan.md, request-types-develop.txt}` | modify / new | NFR-410 |
| `c:\repos\harmony-docs\overview\technology.md` | modify | Mapperly (US1), "CQRS Mediator" (US2); separate repo and PR |

## Tasks

Tasks run in order. `[P]` tasks touch no file used by another `[P]` task. Each code task starts with a test that fails, or, for characterization tests, a test committed green against AutoMapper that the port must keep green. US1 is shippable after T11 (PR #47). US2 starts on `feature/46-replace-mediatr` from develop after #47 merges.

**US1 - mapper (PR #47)**

- [x] **T1** Mapperly spike (scratchpad project, nothing committed under `src/`). Confirm and record the results in Decisions or the Deviations log:
  - what Mapperly 4.3.1 generates, with nullable disabled, for a null source collection and for a null flattening path;
  - `UseReferenceHandling` in a static mapper;
  - get-only target members (must not raise RMG012);
  - constructor mapping for `UpdateListsPositionsResponse`, and `short → byte`;
  - that RMG012, RMG004 and RMG021 become errors through `WarningsAsErrors`;
  - which other RMG diagnostics the real types raise.

  Covers: no requirement (risk reduction). Files: none in the repository. Proof: spike notes in the Deviations log.
- [x] **T2** Characterization tests, committed green against AutoMapper before any `src/` change. Covers FR-404, FR-405, FR-406, FR-407. Files:
  - the `MapperUnderTest` and output tests in `Harmony.Application.UnitTests`, `Harmony.Infrastructure.UnitTests`, `Harmony.Client.Infrastructure.UnitTests` and `Harmony.Integrations.SourceControl.IntegrationTests` (see Files);
  - the new `tests/Harmony.Automations.UnitTests` project and `Harmony.slnx`;
  - `WorkspaceProfileMappingTests` (adapter and trait only).

  The tests:
  - **Output tests:** one per mapping in use (36). Each fills every source member with a distinct value (`MappingSamples`) and asserts every destination value, written by hand from AutoMapper's actual output.
  - **Null tests:** one per collection member and one per flattened or `MapFrom` chain, each with its source set to null. Also the 5 null single sources.
  - **Unmapped tests:** a theory over the 21 members that keep their defaults.

  Proof:
  - `ManagementMappingOutputTests.Map_<Source>To<Dest>_AllMembersMatchPreChangeOutput` (one per mapping)
  - `NullSourceMappingTests.Map_CardWithNullLabels_LabelsEmpty` (FR-405 acceptance) and the rest of its theory over every collection member
  - `NullSourceMappingTests.Map_CardWithoutBoardList_BoardListEmptyCompletedNull` (FR-406), plus the chain theory
  - `UnmappedMemberTests.Map_SourceFullyFilled_BaselineMemberKeepsDefault` (21 cases, FR-407)
  - `IdentityMappingOutputTests.Map_NullUser_ReturnsNull`
  - `ClientMappingOutputTests.Map_LoadCardResponse_CopiesListsNotReferences`
  - `SourceControlMappingOutputTests.Map_BranchToBranchDto_AllMembersMatchPreChangeOutput`
  - `AutomationMappingOutputTests.Map_AutomationTemplate_AllMembersMatchPreChangeOutput`

  All green on AutoMapper, committed as `test(mapping): pin pre-change mapping output`.
- [x] **T3** Mapper settings and fixture-build proof. Covers FR-408, FR-409. Files: `src/Directory.Packages.props` (+ Riok.Mapperly), `src/Directory.Build.props`, `tests/Fixtures/MapperSettings/*`, `MapperSettingsTests.cs`.
  - The fixture has one mapper and three variants selected with `-p:DefineConstants=`: `UNMAPPED_TARGET`, `IGNORE_MISSING` and none.
  - The test runs `dotnet build` into a temporary output folder and checks the exit code and output.

  Proof:
  - `MapperSettingsTests.Build_UnmappedTargetMember_FailsWithRmg012NamingTypeAndMember` (red until the settings exist: the build succeeds with a warning)
  - `MapperSettingsTests.Build_IgnoreOfMissingMember_FailsWithRmg004NamingMember`
  - `MapperSettingsTests.Build_ValidMapper_Succeeds` (control)
- [x] **T4** `ManagementMapper` and the Application call sites; retire the AutoMapper guard. Covers FR-404 to FR-407. Files:
  - `ManagementMapper.cs` (new) and `ManagementProfile.cs` (deleted)
  - the 66 handler files; Application `ServiceCollectionExtensions.cs` and `.csproj`
  - Infrastructure `BoardService.cs` and `SprintService.cs`
  - the 4 retired guard files; the Application `MapperUnderTest`
  - `MoveCard`/`UpdateCardTitle` handler tests; `Infrastructure.IntegrationTests/Harness/ServiceFactory.cs`

  Before it: a `style:` commit for those files. Proof: every T2 Application test is green through the switched adapter, with no expected value changed; the build shows no RMG diagnostic. Deviations log: 6 Application directions deleted.
- [x] **T5** [P] `SourceControlMapper`. Covers FR-404, FR-405. Files: `SourceControlMapper.cs`, `SourceControlProfile.cs` (deleted), Application.SourceControl `.csproj`, `GetCardBranchesHandler.cs`, SourceControl host `Program.cs` (− `AddAutoMapper`), the SourceControl `MapperUnderTest`. Proof: `SourceControlMappingOutputTests.*` stay green.
- [x] **T6** [P] Infrastructure identity mappers; Api and dead registrations. Covers FR-404. Files:
  - `{User,Role,RoleClaim}Mapper.cs` (new), the 3 profiles (deleted)
  - `RoleClaimService.cs`, `RoleService.cs`, `UserService.cs`; Infrastructure `ServiceCollectionExtensions.cs` and `.csproj`
  - Api `Program.cs` (lines 65 and 77) and Api `Mappings/AutomationProfile.cs` (deleted)
  - Automations and Notifications `Extensions/ServiceCollectionExtensions.cs` (dead `AddAutoMapper`)
  - the Infrastructure `MapperUnderTest`

  Proof: `IdentityMappingOutputTests.*` stay green. Deviations log: 5 directions deleted.
- [x] **T7** [P] `AutomationMapper`. Covers FR-404. Files: `AutomationMapper.cs`, `AutomationProfile.cs` (deleted), Automations `Program.cs` (line 83), `GetAutomationTemplatesHandler.cs`, `GetAutomationsHandler.cs`, `AutomationService.cs`, `.csproj`, the Automations `MapperUnderTest`. Proof: `AutomationMappingOutputTests.*` stay green.
- [x] **T8** [P] `ClientMapper`. Covers FR-404, FR-405, NFR-405 (part). Files: `ClientMapper.cs`, `ClientProfile.cs` (deleted), Client.Infrastructure `.csproj`, `_Imports.razor`, `WebAssemblyHostBuilderExtensions.cs`, `Account.razor.cs`, `EditCardModal.razor.cs`, the Client `MapperUnderTest`. Proof: `ClientMappingOutputTests.*` stay green.
- [x] **T9** Remove AutoMapper. Covers FR-401, FR-402, FR-403, NFR-401 to NFR-403. Files: `src/Directory.Packages.props`, `Harmony.Application.csproj`, `Harmony.Persistence.csproj`, `tests/Directory.Build.props`, `PackageReferenceTests.cs`, and `.github/workflows/ci.yml` if warnings fell.

  Proof:
  - `PackageReferenceTests.ProjectsAndPackageLists_ReferenceNoAutoMapper` and `TestProps_SuppressNoAutoMapperAdvisory` (red until this task)
  - the build output has 0 `NU1903` lines (Proof section)
  - code warnings ≤ 585, and `WARNING_BASELINE` is lowered to the new count if lower
- [x] **T10** Browser client check. Covers NFR-405. Files: none.
  - `dotnet publish src/Web/Harmony.Client -c Release -o <tmp>`: no `AutoMapper.dll` in `wwwroot/_framework`.
  - The engineer runs the AppHost and signs in as the seeded admin. Opening a seeded card, adding a checklist item and opening the account page show the same values as on develop, with no new console error. The result is recorded in the PR.
- [x] **T11** US1 docs and regression gate. Covers NFR-404, NFR-407, NFR-409, NFR-410.
  - The ADR is written with `/sdlc-adr`. It records:
    - Mapperly and Mediator, and the alternatives the spec names;
    - the OSI-only rule, and Mediator's licence file checked as MIT (concern 4);
    - that Apache-2.0 and MIT are compatible with Harmony's GPL-3.0 and with a possible move to MIT;
    - the settings, and the triggers for revisiting the choice.
  - Docs:
    - the overview's decision index;
    - `AGENTS.md` warning counts;
    - the overview: layer table (Mapperly), the Known issues entry removed, warning counts, and the R-01 description (line 133);
    - the testing-strategy ADR, line 65;
    - the roadmap known-defect line 542 (removed);
    - spec.md dated notes;
    - harmony-docs `technology.md` (Mapperly), in its own PR.
  - Proof:
    - every AGENTS.md command passes;
    - each test project's pass count is at least develop's, minus the 3 retired guard tests;
    - `--filter-trait "Requirement=FR-40x"` totals are above 0 for FR-401 to FR-409.

**US2 - dispatcher (second PR, `sdlc:high-risk`)**

- [x] **T12** Mediator spike, and the FR-431 baseline. Covers FR-431 (baseline). Files: `docs/features/46-replace-automapper/request-types-develop.txt` (95 names written from develop), plus a scratchpad spike. Confirm:
  - the missing-handler diagnostic ID and severity;
  - generator behaviour with `Assemblies` when the message is in an unscanned assembly and the handler in a scanned one;
  - internal handlers in another assembly;
  - the lifetime of pipeline behaviours under `Scoped`;
  - which service types are registered (for the registration tests);
  - the `IBaseRequest` marker.

  Proof: spike notes in the Deviations log; the list is committed.
- [x] **T12a** Move the 5 automation request types to `Harmony.Application.Automations`, still on MediatR, with no change in behaviour (added after T12; Flagged concern 8, revised). Covers FR-423 and FR-431. Files: the new project and its 5 files (`git mv`, namespaces unchanged), `Harmony.slnx`, the Automations and Client.Infrastructure `.csproj` files, the Automations and client Dockerfiles, the Application.UnitTests `.csproj`, `RequestDeclarationTests` (reads both assemblies) and `Dispatch/RequestHandlerPlacementTests.cs` (new).
  - **Red:** `RequestHandlerPlacementTests.ApplicationRequests_EachHasHandlerInApplication` (FR-423) fails, naming the 5 automation types: every request type in the Application assembly must have a handler in that assembly, because the Api scans only Application. In T14 its `using MediatR` becomes `using Mediator`.
  - **Green:** the move.

  Proof:
  - the placement test passes;
  - `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` passes, finding the 95 names of `request-types-develop.txt`;
  - the solution builds with 0 errors and no new warning, and every test passes;
  - `docker build -f src/Services/Harmony.Automations/Dockerfile .` and `docker build -f src/Web/Harmony.Client/Dockerfile .` succeed.
- [x] **T13** Dispatcher tests first (red: they compile only against Mediator interfaces that do not exist yet). Covers FR-421 to FR-431 and NFR-406. Files: the `Dispatch/*` tests in Application.UnitTests (probe dispatcher configured like the Api: scoped, the real `ResourceAuthorizationBehavior`, substituted user, authorizer and localizer), `SourceControlDispatchTests`, `AutomationsDispatchTests`, `DispatcherRegistrationTests`, the `HarmonyApiFactory` capture hook, and the Application.UnitTests `.csproj`.

  Proof:
  - `DispatcherPipelineTests.Send_Once_RunsHandlerOnce` (FR-421)
  - `Send_HandlerReturnsObject_SenderGetsSameInstance` (FR-422)
  - `Send_DeclaredAllowed_AuthorizesBeforeHandler` (FR-424)
  - `Send_Refused_HandlerNotRun` (FR-425)
  - `Send_Refused_SenderGetsAccessRefusedExceptionWithSameFields` (FR-426)
  - `Send_HandlerSendsInnerDeclaredRequest_InnerRunsDecisionRequestedOnce` (FR-427)
  - `Send_TwoScopes_EachHandlerAndStepGetsOwnScopedServices` (FR-428)
  - `Send_HandlerThrows_SenderGetsSameExceptionInstance` (FR-429)
  - `Send_WithToken_StepAndHandlerGetSameToken` and `Send_CancelledToken_DispatcherDoesNotThrowHandlerSeesCancelled` (FR-430)
  - `RequestInventoryTests.RequestTypes_ThroughMediatorInterface_MatchDevelopList` (FR-431)
  - `HandlerConventionsTests.Handlers_HaveNoMutableInstanceFields` (NFR-406)
  - `DispatcherRegistrationTests.Api_EveryApplicationRequest_HasHandler` (FR-423; it had "ExceptAutomations" in its name before the T12 revision)
  - `Api_HandlersMediatorAndBehavior_AreScoped` and `Api_OnlyPipelineStep_IsResourceAuthorization` (NFR-406)
  - `Api_SendOnce_HandlerRunsOnce` (FR-421, using the `CommandCounter`)
  - `SourceControlDispatchTests.Send_ThroughInterfaceTypedVariable_HandlerRunsOnce` (FR-421) and `Host_EverySourceControlRequest_HasHandler` (FR-423)
  - `AutomationsDispatchTests.Send_GetAutomationTemplates_HandlerRunsOnce` (FR-421), `Host_FiveAutomationRequests_HaveHandlers` (FR-423) and `Host_Handlers_AreScoped` (NFR-406)
- [x] **T14** Port to Mediator, as one atomic change: a package swap in Application cannot be split across consumers. Covers FR-421 to FR-431, NFR-406, NFR-408. Files:
  - `src/Directory.Packages.props`, Application `.csproj`, 95 requests, 90 + 6 + 5 handlers, the behaviour, `AddApplicationLayer`
  - Api `Program.cs`, `.csproj`, controllers and gRPC service
  - Automations `ServiceCollectionExtensions.cs`, controllers, service and `.csproj`
  - SourceControl host `Program.cs`, controllers, service and `.csproj`
  - Infrastructure `CardService`, `BoardService` and seeder
  - `CardSummaryService.cs`
  - test stand-ins: `RecordingMediator`, `SourceControlFactory` (`RemoveAll<IMediator>` and `RemoveAll<ISender>`), webhook tests, `ServiceFactory`, `CardService*Tests`, `RequestDeclarationTests`, `ResourceAuthorizationBehaviorTests`

  Before it: a `style:` commit for those files, and the grep for non-awaited `Send` results. Proof:
  - all T13 tests turn green;
  - the #27 suite (`FR-201` to `FR-260`), `FR-020`, `FR-030`, `FR-110` to `FR-112` and the `NFR-206` refusal-log test pass unchanged;
  - `ResourceAuthorizationBehaviorTests.*` pass with only the lambda shape changed.
- [ ] **T15** Remove MediatR. Covers FR-420, NFR-403. Files: `src/Directory.Packages.props`, `PackageReferenceTests.cs`, the SourceControl integration-test `.csproj` comment, and `ci.yml` if warnings fell. Proof: `PackageReferenceTests.ProjectsAndPackageLists_ReferenceNoMediatR` (red until this task); 0 NuGet audit warnings; code warnings ≤ baseline.
- [ ] **T16** Browser client check. Covers NFR-405. Proof: the published client has no `MediatR.dll` (and still no `AutoMapper.dll`). The engineer repeats the T10 browser check.
- [ ] **T17** SourceControl host and Api suites. Covers NFR-406, NFR-407. Proof: `dotnet test --project tests/Harmony.Integrations.SourceControl.IntegrationTests` passes; the Api tests and integration tests pass.
- [ ] **T18** US2 docs. Covers NFR-410. Files:
  - `AGENTS.md` architecture map ("MediatR" becomes "Mediator", and a line for `src/Core/Harmony.Application.Automations`)
  - the overview's layer table: a row for `Core/Harmony.Application.Automations`, which is also added to the dependencies of Automations and the client (spec note on NFR-410)
  - the overview (lines 43, 64, 107, 186)
  - the 2026-11-30 ADR wording (lines 21, 23, 27, 38)
  - the roadmap: R-14 `done`, line 562
  - harmony-docs `technology.md` ("CQRS Mediator")

  The 2026-11-25 ADR's alternatives table is historical and is left unchanged. Proof: review.
- [ ] **T19** US2 regression gate. Covers NFR-404, NFR-407, NFR-409. Proof: every AGENTS.md command passes; pass counts are not below develop; `--filter-trait` totals are above 0 for FR-420 to FR-431.

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-401 | T9, T11 | Build output: 0 `NU1903` (Proof); no tagged test (spec note; exception accepted by chsakell, 2026-12-04) |
| FR-402 | T9 | `PackageReferenceTests.ProjectsAndPackageLists_ReferenceNoAutoMapper` |
| FR-403 | T9 | `PackageReferenceTests.TestProps_SuppressNoAutoMapperAdvisory` |
| FR-404 | T2, T4-T8 | `*MappingOutputTests.*`, `WorkspaceProfileMappingTests.*`, `IdentityMappingOutputTests.Map_NullUser_ReturnsNull` |
| FR-405 | T2, T4, T5, T8 | `NullSourceMappingTests` collection theory, `ClientMappingOutputTests.*`, `SourceControlMappingOutputTests.*` |
| FR-406 | T2, T4 | `NullSourceMappingTests.Map_CardWithoutBoardList_BoardListEmptyCompletedNull` + chain theory; `WorkspaceProfileMappingTests.Map_CardWithoutBoardList_SetsBoardListEmptyAndCompletedNull` |
| FR-407 | T2, T4 | `UnmappedMemberTests.Map_SourceFullyFilled_BaselineMemberKeepsDefault` (21) |
| FR-408 | T3 | `MapperSettingsTests.Build_UnmappedTargetMember_FailsWithRmg012NamingTypeAndMember` |
| FR-409 | T3 | `MapperSettingsTests.Build_IgnoreOfMissingMember_FailsWithRmg004NamingMember` |
| FR-420 | T15 | `PackageReferenceTests.ProjectsAndPackageLists_ReferenceNoMediatR` |
| FR-421 | T13, T14 | `DispatcherPipelineTests.Send_Once_RunsHandlerOnce`, `DispatcherRegistrationTests.Api_SendOnce_HandlerRunsOnce`, `SourceControlDispatchTests.Send_ThroughInterfaceTypedVariable_HandlerRunsOnce`, `AutomationsDispatchTests.Send_GetAutomationTemplates_HandlerRunsOnce` |
| FR-422 | T13, T14 | `DispatcherPipelineTests.Send_HandlerReturnsObject_SenderGetsSameInstance`; Api authorization matrix (unchanged) |
| FR-423 | T12a, T13, T14 | `RequestHandlerPlacementTests.ApplicationRequests_EachHasHandlerInApplication`, `DispatcherRegistrationTests.Api_EveryApplicationRequest_HasHandler`, `SourceControlDispatchTests.Host_EverySourceControlRequest_HasHandler`, `AutomationsDispatchTests.Host_FiveAutomationRequests_HaveHandlers` (+ `MSG0005` as a build error in all three hosts) |
| FR-424 | T13, T14 | `DispatcherPipelineTests.Send_DeclaredAllowed_AuthorizesBeforeHandler`; #27 Member and Observer rows |
| FR-425 | T13, T14 | `DispatcherPipelineTests.Send_Refused_HandlerNotRun`; #27 `FR-214` suite |
| FR-426 | T13, T14 | `DispatcherPipelineTests.Send_Refused_SenderGetsAccessRefusedExceptionWithSameFields`; Api 404 and 403 rows |
| FR-427 | T13, T14 | `DispatcherPipelineTests.Send_HandlerSendsInnerDeclaredRequest_InnerRunsDecisionRequestedOnce`; `ResourceAuthorizationBehaviorTests.Handle_NestedRequest_SkipsCheck` |
| FR-428 | T13, T14 | `DispatcherPipelineTests.Send_TwoScopes_EachHandlerAndStepGetsOwnScopedServices` |
| FR-429 | T13, T14 | `DispatcherPipelineTests.Send_HandlerThrows_SenderGetsSameExceptionInstance` |
| FR-430 | T13, T14 | `DispatcherPipelineTests.Send_WithToken_StepAndHandlerGetSameToken`, `Send_CancelledToken_DispatcherDoesNotThrowHandlerSeesCancelled` |
| FR-431 | T12-T14 | `RequestInventoryTests.RequestTypes_ThroughMediatorInterface_MatchDevelopList`; `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` (95 found, 15 listed) |
| NFR-401 | T3, T11, T14 | Package licences checked in the ADR; `PackageReferenceTests.AddedPackages_DeclareApprovedOsiLicenceExpression` (added after review) |
| NFR-402 | T3, T14 | `PackageReferenceTests.AddedPackages_PinnedToApprovedStableVersion` (added after review) |
| NFR-403 | T9, T15 | CI warning step; `WARNING_BASELINE` |
| NFR-404 | T11, T19 | Pass counts per project vs develop; review of test diffs |
| NFR-405 | T10, T16 | Publish-output check plus the engineer's browser check |
| NFR-406 | T13, T14, T17 | `DispatcherRegistrationTests.Api_HandlersMediatorAndBehavior_AreScoped`, `AutomationsDispatchTests.Host_Handlers_AreScoped`, `HandlerConventionsTests.Handlers_HaveNoMutableInstanceFields`; Api and SourceControl suites |
| NFR-407 | T11, T17, T19 | Every AGENTS.md command after each PR |
| NFR-408 | T14 | `HiddenAndForbiddenTests.Refusal_Logged_OnceAtInformationWithoutPersonalData` (unchanged) |
| NFR-409 | T2, T3, T13 | `RequirementTagGuardTests` in each project (including the new Automations project) |
| NFR-410 | T11, T18 | Review of the listed documents |

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **Riskiest (US1): a silent change in mapped output**, for example `[]` becoming `null`, a thrown NRE instead of a default, or a dropped member. It would change JSON for the client and SignalR. | Medium / high | T2 pins AutoMapper's actual output before the port: every member, every null collection, every null chain. The port must keep it green with no expected value changed. RMG012 as an error stops a forgotten member at build time. |
| **Riskiest (US2): the authorization step stops running, or runs in the wrong order or lifetime.** It is the security boundary from #27. | Low / critical | T13 dispatcher tests use the Api's settings. `DispatcherRegistrationTests` asserts that the step is the only pipeline step and that it is scoped. The whole #27 suite runs unchanged. PR 2 is `sdlc:high-risk`. |
| Singleton handlers leak a user's context between requests (Mediator's default) | Medium if forgotten / critical | `ServiceLifetime.Scoped` in each host, asserted by registration tests (NFR-406) |
| Scoped reuse of a handler with mutable state within one request | Low / medium | `HandlerConventionsTests.Handlers_HaveNoMutableInstanceFields` |
| The generator in Automations picks up Application's 90 handlers, whose dependencies are not registered, and validation fails at startup | Medium / high | T12 confirmed the risk. Automations scans only `Harmony.Application.Automations` and its own assembly (T12a), so Application's handlers are not in its registration. `AutomationsDispatchTests` builds the real registration with `ValidateOnBuild` |
| The new project is missing from a build path: a Dockerfile's restore step, or a project that needs the 5 types | Medium / medium | T12a builds both Docker images; the solution build covers the rest |
| A `ValueTask` is awaited twice or stored | Low / medium | Grep in T14; all senders `await` directly today (inventory) |
| The cyclic graph overflows the stack without reference handling | Low / high | `UseReferenceHandling = true` in `ManagementMapper` (T1 confirms it works in a static mapper) |
| The client's edit modal mutates the loaded response through shared lists | Low / low | Shallow-copy lists; `ClientMappingOutputTests.Map_LoadCardResponse_CopiesListsNotReferences` |
| Large diffs (about 170 files per PR), and the whitespace rules of `dotnet format --include` | High / low | `style:` commits before each code task; mechanical edits in separate commits from rule ports |
| Fixture-build tests are slow (about 30-60 s), need restore, or race the solution build | Medium / low | A fixture outside `Harmony.slnx`, its own output folder, packages from the local cache; CI already restores |
| Hot spots shared with other branches: `Program.cs` files, `Directory.Packages.props`, `Directory.Build.props`, `Harmony.slnx`, about 100 handler files | High / medium | Short-lived branches; rebase before each PR; no other open feature branch today |
| The warning count changes in either direction (generated code, removed usings) | Medium / low | Measured in T9 and T15; any rise is fixed, and a fall lowers the baseline |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Injected (instance) mappers registered in DI | Keeps the `IMapper`-style constructor parameters for no benefit: no mapper needs a service. Static mappers remove a DI registration per host and the client's assembly scan. |
| Move the 5 automation requests into Automations (concern 8, option 1) | It breaks FR-431: the declaration check would find 90 types, and `UndeclaredRequests` would change. The client also sends 2 of them as request bodies and cannot reference a host. (The chosen design after T12 moves them into their own project, which the client can reference, and lets the check read both assemblies.) |
| Keep the 5 in Application and let Automations scan Application (after T12) | Automations would register Application's 90 handlers, whose repositories it does not register, so startup validation fails (reproduced in T12). Turning that validation off would hide real registration errors. |
| Automations calls its 5 handlers without a dispatcher (after T12) | Automations would be the only host without one, and FR-421 and FR-423 there would be proven only by registration tests. Needs more spec changes than the move. |
| Mediator 3.1 `Types` option to exclude the 5 automation messages from the Api | 3.1 is pre-release only; NFR-402 requires stable 3.0.2. |
| A settings-inspection test for FR-408 and FR-409 | Weaker than the acceptance scenario, which requires compilation to fail (engineer, 2026-12-04). |
| A Roslyn `CSharpGeneratorDriver` test for the mapper settings | Needs `Microsoft.CodeAnalysis.CSharp` and the generator assembly loaded by path; more moving parts than building a fixture. |
| Removing the unused mediator injection from `BoardService` and the seeder | Changes constructors that test stand-ins pass, which goes beyond the edits NFR-404 allows. Left as a later clean-up. |
| Running AutoMapper and Mapperly side by side for one release | Keeps the vulnerable package, so FR-401 is not met. |

## Migration and rollback

There is no database migration, data change, feature flag or contract change. Each PR is reverted on its own: reverting PR 2 restores MediatR and keeps Mapperly, and reverting PR 1 (only before PR 2 merges) restores AutoMapper. Self-hosting teams upgrade with no configuration change.

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` ends with `0 Error(s)`. `dotnet build Harmony.slnx 2>&1 | Select-String 'NU1903'` returns nothing. Code warnings are ≤ `WARNING_BASELINE`.
- Test: `dotnet test --solution Harmony.slnx` passes. Per requirement: `dotnet test --solution Harmony.slnx --filter-trait "Requirement=FR-404" --ignore-exit-code 8` (and each FR/NFR-4xx), with `total` above 0.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` passes (`ServiceFactory` changes).
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` passes, with no expectation changed.
- SourceControl: `dotnet test --project tests/Harmony.Integrations.SourceControl.IntegrationTests` passes.
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` exits 0.
- Package search: `git grep -n -e AutoMapper -- '*.csproj' '*.props'` returns nothing (US1). The same for `MediatR` (US2).
- Client: the published `wwwroot/_framework` has no `AutoMapper.dll` (US1) and no `MediatR.dll` (US2), and the engineer's browser check passes.
- Run: `dotnet run --project src/Aspire/Harmony.AppHost` logs `Distributed application started`. `/healthz/ready` returns 200 on the gateway, the Api, Automations and SourceControl.

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-12-04 | T1 | **Spike results** (Mapperly 4.3.1, `Nullable` disabled, real `Harmony.Application` types, scratchpad only): <br>- A null source collection is passed through as null, as expected; the null-safe list methods are needed. A null flattening path yields the default, with no exception. `Guid? → Guid` leaves `Guid.Empty` for null. A null single source returns null. <br>- `UseReferenceHandling = true` works in a static mapper. <br>- Get-only target members (`GetWorkspaceBoardResponse.TotalItems`, `CardMemberDto.FullName`) raise no RMG012. <br>- `UpdateListsPositionsResponse` maps through its constructor, but receives the **same** dictionary instance; a user copy method is needed (AutoMapper copies). `short → byte` is an explicit cast. <br>- `WarningsAsErrors` turns RMG012, RMG004 and RMG021 into errors. A same-type mapping (`A → A`) assigns the reference and maps no members, so it raises none of them: the FR-409 fixture must use two distinct types. <br>- The draft `ManagementMapper` (20 directions, 21 ignores) raises no other RMG diagnostic. |
| 2026-12-04 | T1 | **Reference handling design** (changes Decisions "Null source collections" and "Cyclic graph"): a user list method that calls a public partial starts a new reference handler for each element, which recurses forever on a real `Card → Sprint → Board → Lists → Cards` cycle. So the four cyclic pairs (`Card → CardDto`, `BoardList → BoardListDto`, `Board → BoardDto`, `Sprint → SprintDto`) are private partials with a `[ReferenceHandler] IReferenceHandler` parameter, which carry the configuration. Their public entry points are user-written wrappers, marked `[UserMapping(Default = false)]`, that create a `PreserveReferenceHandler`. The null-safe list methods on the cycle path take the handler too, so one handler covers a whole graph, as AutoMapper's single resolution context does. Call sites are unchanged. |
| 2026-12-04 | T1 | **Counts in Files that change:** `ManagementProfile` has 26 directions, of which 20 are ported (6 deleted, see Decisions), not "26 ported". Infrastructure ports 5 directions, not 4: `HarmonyRoleClaim → RoleClaimResponse`, `RoleClaimRequest → HarmonyRoleClaim`, `HarmonyRole → RoleResponse`, `HarmonyUser → UserResponse` and `HarmonyUser → UserPublicInfo`. The total of 36 is unchanged (20 + 5 + 5 + 1 + 5). |
| 2026-12-04 | T2 | **Characterization tests, as committed** (all green on AutoMapper on the first run, with no expected value adjusted): <br>- Application: 20 output tests, plus `Map_CardInCyclicGraph_MapsEachSourceOnceAndKeepsTheCycle` (pins AutoMapper's reference preservation, FR-404) and `Map_NullSprint_ReturnsNull`; `NullSourceMappingTests` has 17 collection cases and 18 chain cases; `UnmappedMemberTests` adds `BaselineMembers_Count_IsTwentyOne`. <br>- SourceControl: the 4 nested mappings are reached through `ToBranchDto`, the only one called directly, so the adapter has one method. <br>- Infrastructure: 4 null single sources (user to `UserResponse` and to `UserPublicInfo`, role, role claim), not 1. <br>- Client: `ClientMappingOutputTests` also holds the FR-405 theory (9 collections). AutoMapper keeps the same `SprintDto` and `IssueTypeDto` instances and copies each same-type list with the same elements; both are pinned. <br>- Automations: the adapter maps a list, as the handler does, plus `Map_AutomationTemplates_KeepsOrder`. <br>**Pass counts on develop** (for NFR-404): Application 152, Infrastructure 70, Client 21, SourceControl 32, ApiGateway 5; total 280. After T2: 401. |
| 2026-12-04 | T3 | The fixture's `Directory.Build.props` also moves `bin` and `obj` to the folder the test passes as `-p:FixtureArtifacts`, so a fixture build writes nothing into the repository and two runs never share `obj`. The test strips inherited `MSBuild*` environment variables, so an IDE's MSBuild cannot leak into the child build. Each fixture build takes about 2 s (the risk table estimated 30-60 s). RMG021 is set but has no fixture variant: the plan proves only RMG012 and RMG004, and T1 confirmed RMG021. |
| 2026-12-04 | T4 | **Deleted, not ported** (as decided): `WorkspaceDto → Workspace`, `BoardDto → Board`, `UserResponse → UserWorkspaceResponse`, `Card → GetBacklogItemResponse`, `CardDto → CardCreatedMessage`, `CardActivity → CardActivityDto`. <br>**`ManagementMapper` API:** besides one method per direction, the list calls of the handlers and services became null-safe list methods: `ToCardDtos`, `ToBoardDtos`, `ToBoardListDtos`, `ToSprintDtos`, `ToWorkspaceDtos`, `ToGetWorkspaceBoardResponses`, `ToGetBoardListResponses`, `ToCardMemberDtos`, `ToIssueTypeDtos` (`Map<List<X>>` became `ToXs`). Those of the cyclic types share one reference handler across the list, as AutoMapper's one context did. <br>**Found by the T2 tests:** Mapperly uses a user method only for its exact type pair. The first draft's null-safe helpers for the cyclic lists took `IEnumerable<T>`, so Mapperly generated its own null-passing `List<T>` mappings, and 6 FR-405 cases failed. The helpers now take `List<T>`; no test changed. <br>**Other files:** `ServiceFactory` passed the mapper only to `BoardService`, so its shared AutoMapper instance and the `Microsoft.Extensions.DependencyInjection` using it needed are gone. `Harmony.Application.csproj` keeps its AutoMapper reference until T9, because SourceControl, Infrastructure, Automations and the client still get it through Application; the Api still registers AutoMapper until T6. With the 3 guard tests retired, the Application project has 233 tests (develop 152, + 81 from T2, + 3 from T3, − 3 retired); the solution has 401. |
| 2026-12-04 | T5 | `SourceControlMapper` maps the 5 directions of `SourceControlProfile` with no deletions: `ToBranchDto` is public, the 4 nested pairs are private partials, and null-safe methods map `List<Commit>`, `List<PullRequest>`, `List<RepositoryUser>` and copy `List<string>` (FR-405). It needs no reference handling, because the branch graph has no cycle. `BranchDto.RepositoryUrl`, `RepositoryName` and `Provider` are ignored; the handler still sets the first two. The host's `Program.cs` also lost the commented-out `AddAutoMapper` line and the `using` lines (`System.Reflection`, the mappings namespace) that only the registrations used. The `style:` commit before it formats `GetCardBranchesHandler.cs` only (2 whitespace fixes). SourceControl tests: 45 pass; solution: 401. |
| 2026-12-04 | T6 | **Deleted, not ported** (as decided): `RoleClaimResponse → HarmonyRoleClaim`, `HarmonyRoleClaim → RoleClaimRequest`, `RoleResponse → HarmonyRole`, `UserResponse → HarmonyUser`, and the Api's `AutomationTemplateProto → AutomationTemplateDto` (its `AutomationProfile` was registered but nothing in the Api mapped with it). <br>**Ported:** 5 directions in `UserMapper`, `RoleMapper` and `RoleClaimMapper`. Besides the `T? ToX(S? s)` methods, the services' list calls became `ToUserResponses`, `ToRoleResponses` and `ToRoleClaimResponses`, which return an empty list for null, as AutoMapper did. `RoleClaimRequest → HarmonyRoleClaim` stays non-nullable, because its one caller maps each request of a list. <br>**Also removed,** because only the deleted registrations used them: `using System.Reflection` in the Infrastructure `ServiceCollectionExtensions.cs`, `using Harmony.Api.Mappings` in the Api `Program.cs`, and `using Harmony.Infrastructure.Mappings` in the Automations and Notifications extensions. The `style:` commit before it formats the Infrastructure `ServiceCollectionExtensions.cs` and `RoleService.cs` only. <br>Solution: 401 tests pass; integration (Docker): 133 pass; Api (Docker): 848 pass. |
| 2026-12-04 | T7 | `AutomationMapper` maps the 1 direction of the Automations `AutomationProfile`; `ToAutomationTemplateDtos` returns an empty list for null, as AutoMapper did. `GetAutomationsHandler` and `AutomationService` only injected `IMapper` and lost it. **Also removed:** `using System.Reflection` in the Automations `Program.cs` (only the registration used it), and the commented-out `AddAutoMapper` line in the Automations `Extensions/ServiceCollectionExtensions.cs`, a file the plan lists for T6. The `style:` commit before it formats `AutomationService.cs` only (whitespace, 12 lines). No test hosts the Automations service, so the 2 `AutomationMappingOutputTests` are its proof; solution: 401 tests pass. |
| 2026-12-04 | T8 | `ClientMapper` maps the 5 directions of `ClientProfile`. A list the model keeps as DTOs (attachments, members, labels, children, issue types, board lists, links) is copied into a new list holding the same DTOs; `Sprint` and `IssueType` stay the same instance, Mapperly's default for a same-type member (all pinned by `Map_LoadCardResponse_CopiesListsNotReferences`). <br>**Added, not in the plan:** `ToPosition(short)` calls `Convert.ToByte`, as AutoMapper converted `BoardListDto.Position` to the model's `byte`: a position above 255 still throws instead of wrapping, which Mapperly's default cast would do. The generated code was checked to use it and the copy methods. <br>**Format:** `EditCardModal.razor.cs` fails the full `dotnet format --verify-no-changes` with CA2022 at line 226 (`ReadAsync` into the attachment buffer may read less than the file), which was already there (commit `4abe0674`) and is outside this feature. Its `whitespace` and `style` checks exit 0; the other changed files pass the full check. The `style:` commit before it formats `WebAssemblyHostBuilderExtensions.cs` only. <br>Client tests: 36 pass; solution: 401. |
| 2026-12-04 | T3 | **Fixed after T8:** the fixture-build test failed with CS0579 (duplicate assembly attributes) once VS Code's C# language server had loaded `tests/Fixtures/MapperSettings/MapperSettings.csproj` and built it in place, into `bin` and `obj` beside it. The fixture moves its own `obj` to the test's temp folder, so the SDK no longer excluded the in-tree one and compiled the IDE's generated `AssemblyInfo.cs` a second time. The fixture's `Directory.Build.props` now adds `bin\**` and `obj\**` to `DefaultItemExcludes`; `MapperSettingsTests` pass with those folders present. |
| 2026-12-04 | T9 | `PackageReferenceTests` reads every `*.csproj`, `*.props` and `*.targets` outside `bin` and `obj` as XML. `ProjectsAndPackageLists_ReferenceNoAutoMapper` also refuses an `AutoMapper.*` sub-package and an `Update` item, so T15 can reuse `References("MediatR")`. `TestProps_SuppressNoAutoMapperAdvisory` checks every build file under `tests/`, not only `tests/Directory.Build.props`. Both failed first on the 3 references and the 3 suppressions. <br>The licence comment in `src/Directory.Packages.props` now names MediatR only. <br>**Warnings** (`dotnet build Harmony.slnx --no-incremental -tl:off`, counted as the CI step does): 585, all code, 0 NuGet and 0 `NU1903` (90 before). Code warnings are unchanged, so `WARNING_BASELINE` stays 585 and `ci.yml` is not changed. AGENTS.md's counts are updated in T11. <br>Solution: 403 tests pass (401 + 2). |
| 2026-12-04 | T10 | **Publish:** `dotnet publish src/Web/Harmony.Client -c Release` writes 380 files to `wwwroot/_framework`, none of them AutoMapper. Blazor ships assemblies as `.wasm` (Webcil), not `.dll`, so the check looks for any `AutoMapper*` file. `Riok.Mapperly.Abstractions.wasm` (20 KB with Brotli) ships, because the package reference does not exclude runtime assets; nothing reads its attributes at runtime. `MediatR.Contracts.wasm` still ships until US2 (T16). <br>**Browser check (engineer, 2026-12-04):** a seeded card, a new checklist item and the account page show the same values as on develop, with no console error. The engineer had to create the Api's `Files` folder before the Api would start; that defect predates this branch and is fixed separately on this branch. |
| 2026-12-04 | — (#48) | **Added at the engineer's request, outside the spec:** the Api did not start without a `Files` folder in its current directory, because `PhysicalFileProvider` throws for a missing root (#48; the folder left the repository in d95843e0). `Program.cs` now creates the folder before serving `/Files`. `ApiTestHost` no longer creates `Files`, so the Api suite starts the Api in an empty folder; `FilesFolderTests.Startup_NoFilesFolder_StartsAndCreatesIt` (`Bug=48`) failed first with that `DirectoryNotFoundException`. Api tests: 849 pass (848 + 1); code warnings stay 585. The PR body adds `Fixes #48`. #49 (the CA2022 read in `EditCardModal.razor.cs`, see T8) is filed, not fixed here. |
| 2026-12-04 | T11 | **ADR:** `docs/adr/2026-12-04-source-generated-mapping-and-dispatch.md`, `status: proposed` until the architects approve it in #47 (accepted by chsakell on 2026-12-04, with the overview's decision index). It records the Mediator choice now, though Mediator lands in PR 2. <br>**Docs:** <br>- The testing-strategy ADR gets a dated note under its guard line, rather than an edit of the accepted text. <br>- The overview's warning entry is rewritten (585, all code). It also names #49 for CA2022. The Known issues entry for the vulnerable package is removed. <br>- The roadmap line is removed as planned; R-14 stays `in progress` until PR 2. <br>- spec.md gets 3 dated notes: the Api's `AutomationProfile` was deleted, the `.wasm` publish check, and #48 in PR 1. <br>- harmony-docs: `overview/technology.md` lists "Mapperly mapping", on branch `feature/46-replace-automapper` from `main`, draft PR chsakell/harmony-docs#4, merged with the release. <br>**Regression gate** (develop at `origin/develop`, in a temporary worktree): <br>- Build: `--no-incremental`, 0 errors, 585 warnings, 0 `NU1903`. <br>- Tests, branch vs develop: Application.UnitTests 235 vs 152; ApiGateway.UnitTests 5 vs 5; Client.Infrastructure.UnitTests 36 vs 21; Infrastructure.UnitTests 79 vs 70; SourceControl.IntegrationTests 45 vs 32; Automations.UnitTests 3 (new project); Api.IntegrationTests 849 vs 848; Infrastructure.IntegrationTests 133 vs 133. All pass, and none is below develop. <br>- Format: the full check passes for 113 of the 114 changed `.cs` files; `EditCardModal.razor.cs` passes `whitespace` and `style` (CA2022, see T8). <br>- `--filter-trait` totals: FR-402 1, FR-403 1, FR-404 52, FR-405 36, FR-406 19, FR-407 22, FR-408 2, FR-409 2. FR-401 has no test, as the traceability table says: its proof is the build output. |
| 2026-12-04 | T9, T11 (correction) | **The branch added 8 code warnings; the T9 and T11 entries were wrong.** They compared the branch's 585 with `WARNING_BASELINE` (585), not with a develop build. `/sdlc-verify` built both from fresh worktrees with SDK 10.0.404: develop `27c3243e` has 577 code warnings, the branch had 585. NFR-403 forbids the mapper adding a warning. The 8: <br>- **CS8602 ×4** in the generated `ManagementMapper.g.cs`: the cyclic partials were declared in nullable-disabled code, so Mapperly emitted the reference handler as `IReferenceHandler?` and then dereferenced it. Those 4 declarations are now in `#nullable enable`, with the handler non-null and the source and result nullable, so the generated null checks stay. <br>- **CS8604 ×4** in `RoleClaimService.GetByIdAsync`, `RoleService.GetByIdAsync`, `UserService.GetAsync` and `GetPublicInfoAsync`: they passed the mappers' `T?` results to `SuccessAsync(T)`, where AutoMapper's `Map<T>` had been typed non-null. They now pass `result!`. An unknown id still returns success with null data, as on develop; changing that is outside FR-404. <br>**Result:** 577 code warnings, the same as develop, and no warning in generated code. `WARNING_BASELINE` falls to 577 (NFR-403). The workflow file is changed by the engineer, because the SDLC guard blocks agent writes to `.github/workflows/`. `AGENTS.md` and the overview say 577. The overview's breakdown is also corrected: CS8618 x264 and CS8602 x134, and CA2022 only in `EditCardModal.razor.cs`, because `Account.razor.cs` no longer reads a stream. Solution: 403 tests pass. |
| 2026-12-04 | — (#49) | **Added to make CI pass, outside the spec:** CI's "Check formatting of changed files" runs the full `dotnet format` check, analyzers included, so the older CA2022 in `EditCardModal.razor.cs` failed the Build and test job once T8 changed that file (T8 had only checked `whitespace` and `style`). The engineer asked for the CI failure to be fixed. The modal's single `ReadAsync` moved unchanged into `Harmony.Client.Infrastructure/Helper/StreamHelper.cs`, and two `Bug=49` tests in `StreamHelperTests` (a stream that returns one byte per read, a short stream) failed first (`317b386c`). `ReadExactlyAsync` fixes it (`ea042493`), and the modal now disposes the browser file stream. Files outside "Files that change": `StreamHelper.cs`, `StreamHelperTests.cs`. Fresh build: 576 code warnings (577 minus the CA2022), so `WARNING_BASELINE`, AGENTS.md and the overview go to 576 (NFR-403); the workflow line is changed by the engineer. |
| 2026-12-04 | T3, T9, T11 (review) | **`/sdlc-review` of #47** (independent reviewer, 27c3243e..ea9a9e65; no bug or security finding). <br>- **Important, FR-401 and the process NFRs have no tagged test** (REVIEW.md, Compliance). NFR-401 and NFR-402 now have tests: `PackageReferenceTests.AddedPackages_DeclareApprovedOsiLicenceExpression` reads the nuspec's licence expression, and `AddedPackages_PinnedToApprovedStableVersion` checks one stable pin; each was shown to fail with a wrong expected value. FR-401 and NFR-403 to 405, 407, 409 and 410 keep the proof the Coverage table names; spec notes record the exception, which chsakell accepted on 2026-12-04. <br>- **Nits fixed:** the package scan reads only `src` and `tests` (no build file lives elsewhere); the mapper-settings control build looks for `: warning RMG` and `: error RMG`, case-sensitive, not any "rmg" text; spec #5 has a note that FR-016 and FR-017 lost their tests with the guard. <br>- **Nit, noted here:** the `CardService*Tests` row in "Files that change" did not apply to US1, because `CardService` never took `IMapper`; those files change only in US2. The `ApiTestHost` edit belongs to #48 (see that row). <br>- **Nit, not taken:** "the style commits added a UTF-8 BOM to about 15 files". No modified `.cs` file gained a BOM (0 of them); the BOM shows in the diff because each file's first line, `using AutoMapper;`, changed. 869 of 946 `.cs` files under `src` have one. |
| 2026-12-04 | T12 | **Mediator 3.0.2 spike** (scratch solution outside the repository: a messages-only library, a handlers library with a public and an internal handler and a pipeline step, and a host with `AddMediator` scoped, `GenerateTypesAsInternal` and `PipelineBehaviors`; built with `ValidateOnBuild` and `ValidateScopes`). <br>- **Missing handler:** `MSG0005` ("found message without any registered handler"), severity warning. It is reported only for request types in a scanned assembly. <br>- **`Assemblies` covers request types too:** with only the handlers' assembly listed, a request type from another assembly gets no handler, with no warning, and `Send` throws `MissingMessageHandlerException`. Listing both assemblies, or leaving `Assemblies` out (every referenced assembly), works. 3.0.2 has no per-type filter. <br>- **Internal handlers** in another assembly break the generated code (CS0122), so `AdvancedSearchCommandHandler` and `GetCardBranchesHandler` become public, as planned. <br>- **Lifetimes under `Scoped`:** each handler and each pipeline step is created once per scope (1 in the first scope, 2 after the second). <br>- **Registrations:** `Mediator`, `IMediator`, `ISender`, `IPublisher` (scoped; `IMediator` and `ISender` resolve to different instances), each handler as itself and as `IRequestHandler<,>` (scoped), `RequestHandlerWrapper<,>` (singleton), and `IPipelineBehavior<,>` closed for every request type of a scanned assembly (scoped), including a request without a handler. <br>- **Marker:** `Mediator.IBaseRequest` (`IMessage`). `Send` through an `IRequest<T>`-typed variable runs the handler of the runtime type. <br>- **Baseline:** `request-types-develop.txt` lists the 95 types that the `IBaseRequest` filter finds in `Harmony.Application` on develop (`8f86c25d`). <br>**Open, blocks T13 and T14 (owner's decision):** the plan's Automations registration (`Assemblies = [<Automations marker>]`) leaves the 5 automation requests, which live in Application, without a handler at runtime. Adding Application to `Assemblies` registers Application's 90 handlers in Automations too; their repositories are not registered there, so `ValidateOnBuild` (on in Development) stops the host. The spike reproduces both outcomes. |
| 2026-12-04 | T12 (decision), T12a | **The T12 blocker is resolved (chsakell, 2026-12-04):** the 5 automation request types move to a new project, `src/Core/Harmony.Application.Automations`, with their names and namespaces unchanged. Automations and Client.Infrastructure reference it, but the Api does not. The alternatives were: <br>- Automations calls its 5 handlers without a dispatcher; <br>- the Mediator 3.1 pre-release with its `Types` filter, which breaks NFR-402; <br>- scanning Application in Automations with startup validation turned off. <br>**Plan changes:** <br>- new task T12a, done before T13 while still on MediatR, so that the move is checked on its own; <br>- Decisions "AddMediator per host", "Flagged concern 8" and "FR-431 baseline"; <br>- Files that change: the new project, `Harmony.slnx`, 2 `.csproj` references, 2 Dockerfiles, the Application.UnitTests `.csproj` and `RequestHandlerPlacementTests`; <br>- the Api raises `MSG0005` to an error instead of suppressing it; <br>- `DispatcherRegistrationTests.Api_EveryApplicationRequest_HasHandler` loses "ExceptAutomations" from its name; <br>- T18 adds the project to `AGENTS.md` and the overview; <br>- a new Risks row and 2 new Alternatives rows. <br>**Spec:** dated notes on Terms (Request, the Automations service), the components table, the FR-423 and FR-431 acceptance scenarios, NFR-404 (`RequestDeclarationTests` reads two assemblies; the test project references the new one), NFR-410 and Flagged concern 8. |
| 2026-12-04 | T12a | **Done as planned.** <br>- **Red:** `RequestHandlerPlacementTests.ApplicationRequests_EachHasHandlerInApplication` failed, naming exactly the 5 automation types. <br>- **Green:** the 5 files moved with `git mv` to `src/Core/Harmony.Application.Automations/Features/Automations/...`, with no content change. The new `.csproj` depends only on Application, and a comment says why the project exists. <br>- **`RequestDeclarationTests`:** only the assembly list changed (plus its `using` and a comment). A reflection check on the built assemblies found 90 request types in Application and 5 in the new project, the same 95 names as `request-types-develop.txt`. <br>- **`Harmony.slnx`:** `dotnet sln add` also wrote an empty `/docker/k8s/overlays/` folder entry, which was removed. <br>- **Dockerfiles:** both images build. Their build stage runs `dotnet build`, which restores again, so the image builds would pass even without the new `COPY` line; the line keeps the cached restore layer complete. <br>- **Results:** clean build (`--no-incremental`): 0 errors, 576 warnings (the same as develop), 0 NuGet warnings. Solution: 408 tests pass (407 + 1). Format of the 7 changed `.cs` files: exit 0. |
| 2026-12-04 | T13 | **Red as planned:** the `src` projects build; the solution build fails only in the 4 test projects, all for the missing Mediator abstractions (CS0246/CS0234 for the `Mediator` namespace; in Application.UnitTests the generator also reports MSG0008, "could not find symbol", and MSG0000). The commit stays local until T14 is green, because CI would fail on it. <br>**Differences from the plan:** <br>- `Mediator.Abstractions` and `Mediator.SourceGenerator` 3.0.2 are added to `src/Directory.Packages.props` now, not in T14, so that the generator reference restores and the red state is a compile error, not a failed restore. <br>- The probe dispatcher has its own file, `Dispatch/ProbeDispatcher.cs`. It calls `AddApplicationLayer`, then replaces the authorizer with a substitute and adds the Api's `AddMediator` options over the test assembly. <br>- The Application.UnitTests `.csproj` has `NoWarn` `MSG0005`, because the test assembly holds `ResourceAuthorizationBehaviorTests`' request stand-ins, which have no handler on purpose. It also references Application.SourceControl, so `HandlerConventionsTests` covers its 6 handlers, including `CreatePushCommandHandler`, which sends twice in one scope. `TestProjectIsolationTests` allows both projects. <br>- `HarmonyApiFactory` needed no change: it already exposes `ServiceDescriptors`. <br>- `SourceControlFactory` gets `WithDispatcher(repository)`, which keeps the real dispatcher and replaces only the repository; the webhook tests keep `RecordingMediator`. <br>- `Api_SendOnce_HandlerRunsOnce` sends `CreateCheckListItemCommand` and counts its `INSERT INTO "CheckListItems"` commands, because a second run of `UpdateListItemCheckedCommand` in the same scope would change nothing. The test sets the owner as the HTTP context user, so the real step checks the request. <br>- FR-430: the step passes on only what it receives, so the handler receiving the sender's token is the proof for the step too (test comment). <br>- `AutomationsDispatchTests` also builds with `ValidateOnBuild`, which proves that the Automations registration no longer includes Application's handlers. |
| 2026-12-04 | T14 | **Done; differences from the plan:** <br>- **Before it:** the `style:` commit (`dotnet format whitespace` on the 239 files; 18 changed, `dotnet format style` changed none). The grep found 119 `Send` calls, each awaited directly, so none changed. <br>- **`src/Directory.Packages.props`** is not changed here: T13 added the Mediator versions. <br>- **The behaviour** keeps its type parameter names; `TRequest` gains the `IMessage` constraint, and `next()` becomes `next(request, cancellationToken)`. <br>- **`AddApplicationLayer`** registers only the step's services, with a comment saying the host's `AddMediator` adds the step. The Api's two MediatR registrations become one `AddMediator` call. The unused `using System.Reflection` goes from `AddApplicationLayer` and the Api's `Program.cs`. <br>- **`CacheKeys.cs`** had an unused `using MediatR`, which is deleted, not swapped. <br>- **`SourceControlFactory`** keeps only `RemoveAll<IMediator>`: the SourceControl host injects no `ISender`. Only its comment changed. <br>- **`RecordingMediator`:** the substitute's async lambda moved into `RecordAsync`, which returns `ValueTask`, because NSubstitute's `Returns` would not take an async lambda for a `ValueTask<T>` member (CS1660). <br>- **`ResourceAuthorizationBehaviorTests`:** besides the `next` lambdas (`(_, _) => ValueTask.FromResult(...)`), the `Should.ThrowAsync` wrappers became `async () => await ...`, because Shouldly takes a `Func<Task>`. No assertion changed. <br>- **T13 tests:** 2 nullability errors (CS8620) showed once they compiled: `RequestInventoryTests` (`FullName!`) and `AutomationsDispatchTests` (a cast to the cache's `List<AutomationTemplate>?`). No assertion changed. <br>- **`ServiceFactory`, `CardService*Tests`, `RequestDeclarationTests`, `RequestHandlerPlacementTests`, `WebhookLockTests`:** only the `using`. <br>- **`MSG0005`** is an error in the 3 hosts. Checked once in the Api: without `GetUserHandler`'s interface the build fails with `MSG0005` naming `GetUserQuery` (the file was then restored). <br>**Results:** clean build (`--no-incremental`): 0 errors, 576 warnings (as develop), 0 NuGet and 0 `MSG` warnings. Solution: 425 tests pass (408 + 17 T13 tests). Api tests: 853 pass (849 + 4), with the #27 suite and the refusal-log test unchanged. Integration tests: 133 pass. Format of the 235 changed `.cs` files: exit 0. |
