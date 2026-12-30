---
id: 62
title: Every list has a status category, and completion dates are reliable
artifact: plan
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:plan-approved label is added
created: 2026-12-30
spec: ./spec.md
---

# Plan: Every list has a status category, and completion dates are reliable

## Context

R-18 (#62). Today a list's category (`BoardList.CardStatus`) can be empty, only the default Done list counts as done, and only the move card request writes a completion date. It writes the date in server local time, again on every reorder inside Done, and sends the completed email each time. The spec (approved: `sdlc:spec-approved` added by chsakell on 2026-12-30 on PR #63) makes the category required and changeable. It also adds one completion rule that every placement action applies, and shows the category away from the board.

Decisions taken while planning (owner, 2026-12-30):

- **Observer on the board page (FR-732).** The client cannot tell an Observer from a Member today. `GetBoardResponse` gains one additive field, `CanChange`, filled from the caller level that the authorization step already computes (`ResourceAuthorizationContext.Decision.CallerLevel`). This departs from the spec's "board query: no shape change" (API contract table); the field is additive, so old clients are unaffected.
- **FR-707, third scenario.** The scenario cites a spec #56 rule that refuses a move to sprint into a Completed sprint. No such rule exists: #56 guards only start, complete, edit and delete. No new rule is added. The clause is proved by the refusals that exist: a refused sprint completion (#56 FR-601) and a failed move to sprint. Neither stores a completion date or publishes an email.

## Approach

The completion rule is one static, pure function in Application, `CardCompletion.Apply(card, wasInDone, isInDone, utcNow)`. It sets, keeps or clears `Card.DateCompleted` and returns whether the issue entered Done. Every placement path calls it before its own single save. Paths that place many cards (`CardService` moves) return which cards entered Done, and the request handler publishes the completed email for each of them after the save. Publishing stays in handlers and never happens inside the board lock (ADR 2026-12-08 rule 4). The entity stays anemic, as everywhere else in the domain (ADR 2026-11-30 rule 5). The time comes from the `TimeProvider` the Api already registers.

The category becomes non-nullable in the entity, DTOs and database. The migration in each provider runs an explicit `UPDATE ... WHERE CardStatus IS NULL` and then alters the column without a default. The board-lists cache tolerates entries written before the upgrade.

Change category (new) and list status (changed) follow spec #56's handler shape exactly: input refusals, then `await using` `IBoardLock`, then reads, then 409 checks in requirement-ID order, then writes, then commit. Cache update and SignalR publish come after the commit. The new SignalR message copies `BoardListTitleChanged` end to end. Tests reuse the #35/#56 harness: `[BothProviders]`, real handlers over real repositories, the pause interceptor and the lock-wait probe.

### Completion rule

```csharp
// src/Core/Harmony.Application/Features/Cards/CardCompletion.cs
public static class CardCompletion
{
    /// returns true when the card entered Done (the caller publishes one CardCompletedNotification after its save)
    public static bool Apply(Card card, bool wasInDone, bool isInDone, DateTime utcNow);
}
```

| Before | After | `DateCompleted` | Returns |
|---|---|---|---|
| not in Done (other list, backlog, new card) | in Done | `utcNow` (`DateTimeKind.Utc`) | `true` |
| in Done | in Done | unchanged (empty stays empty) | `false` |
| any | not in Done | `null` | `false` |

"In Done" means the card is in a list whose `CardStatus == DONE`, whatever the list's status (open or archived). Callers pass `timeProvider.GetUtcNow().UtcDateTime`.

### Each placement path

| Path | Source category from | Target category from | Save | Email published by |
|---|---|---|---|---|
| `MoveCardCommandHandler` (with position, without position, child path) | `card.BoardList` (already loaded by `GetWithBoardList`), captured before the move | `IBoardListRepository.Get(request.ListId)` before the move; no list means backlog (not Done) | The rule runs before `PositionCard` / `_cardRepository.Update`, so the date is stored in the move's own save. The second save (old lines 106-117) is removed. | handler, after the save |
| gRPC `MoveCardToList` (Api) | include `BoardList` in the load | `IBoardListRepository.Get(listId)` | one `Update` | the gRPC service, after the save (`INotificationsPublisher` is injected) |
| `CardService.MoveCardsToSprint` | cards loaded with `Include(BoardList)` | `IBoardListRepository.Get(boardListId)` | one `UpdateRange` | `MoveToSprintCommandHandler`, from `PlacedCards.EnteredDone` |
| `CardService.ReactivateCards` | same | same | one `UpdateRange` | `ReactivateCardsCommandHandler` |
| `CardService.AddCardToSprint` (create sprint issue) | none (new card) | `IBoardListRepository.Get(boardListId)` | one `CreateAsync` | `CreateSprintIssueCommandHandler` |
| `CardService.MoveCardsToBacklog` | not needed | not in Done | one `UpdateRange` (rule replaces the inline `DateCompleted = null`) | never enters Done |
| `CreateCardCommandHandler`, `CreateChildIssueCommandHandler` | none (new card) | `IBoardListRepository.Get(request.ListId)` | one `CreateAsync` | handler, after the save |
| `CompleteSprintCommandHandler`, `DeleteSprintCommandHandler` (#56) | via `MoveCardsToSprint` / `MoveCardsToBacklog` | a TODO/IN_PROGRESS list or the backlog | inside the lock | never enters Done (pending issues are never in Done, and destinations are never Done), so these handlers publish nothing; only the return type of `MoveCardsToSprint` changes for them |

`PlacedCards` is a new contract record in `Harmony.Application/Contracts/Services/Management`:

```csharp
public sealed record PlacedCards(List<Card> Cards, IReadOnlyCollection<Guid> EnteredDone);
```

`MoveCardsToSprint`, `ReactivateCards` and `AddCardToSprint` return `IResult<PlacedCards>`; `MoveCardsToBacklog` keeps `IResult<List<Card>>`. `CardService` gains `TimeProvider`. `IBoardListRepository` is already injected there.

### Change category

`UpdateListCategoryCommand : BaseBoardCommand, IRequest<Result<UpdateListCategoryResponse>>, IResourceRequest` in `Features/Lists/Commands/UpdateListCategory/`. It has `Guid ListId` and `BoardListCardStatus? CardStatus`, with no `[Required]` (MVC would answer 400 before the handler; see #56's review). It declares `RequiredAccess.Change`, `Primary(ResourceKind.List, ListId)` and `WritesOwningBoard(declaration)`. The controller sets `command.ListId = id` from the route.

Handler, in order:

1. Input refusal if `CardStatus` is null or not `Enum.IsDefined` (FR-713).
2. `await using var transaction = await _boardLock.BeginAsync(request.BoardId, ct)`.
3. Load the list and the board (`IBoardRepository.GetAsync`).
4. Retrospective board: 409 (FR-716).
5. Same category: commit nothing, return success, publish nothing (FR-719).
6. Changing an open Done list away from `DONE` when `IBoardListRepository.CountOpenDoneLists(boardId, exceptListId: list.Id) == 0`: 409 (FR-717).
7. `Update`, then `CommitAsync`.
8. After the commit, with `CancellationToken.None`: update the cached list's `CardStatus` (as `UpdateListStatus` does with `CacheKeys.BoardLists`), then publish `BoardListCategoryChangedMessage(BoardId, ListId, CardStatus)` with `NotificationType.BoardListCategoryChanged` and `RoutingKeys.SignalR` (FR-720).

Response: `UpdateListCategoryResponse(BoardId, ListId, CardStatus)`, message "List category updated". Refusal texts live in `Features/Lists/ListCategoryMessages.cs` (constants, localized through `IStringLocalizer`):

- Unknown or missing value: "Choose To Do, In Progress or Done"
- Retrospective board: "The lists of a retrospective board have no category"
- Last open Done list: "A board needs at least one open Done list"

### List status (archive or delete)

`UpdateListStatusCommandHandler` is rewritten to the same shape. Lock, load the list, then refuse with 409 "A board needs at least one open Done list" (FR-718) when all of these hold:

- the new status is `Archived` or `Deleted`,
- the list is open and `DONE`,
- `CountOpenDoneLists(boardId, list.Id) == 0`.

Then reorder (archive), `Update`, commit. The cache update and `BoardListArchivedMessage` move after the commit, unchanged otherwise. A missing list stays as today (the authorization step already answers 404 for an unknown list).

### Create list

`CreateListCommand` gains `BoardListCardStatus? CardStatus`. The handler checks:

1. Input refusal for an undefined value (FR-713).
2. Load the board type (`IBoardRepository.GetAsync`, before the create). A category named on a Retrospective board is refused with 409, the Retrospective text (FR-712).
3. Store `CardStatus ?? TODO` (FR-711).

No lock: board type never changes, and adding a list cannot take a Done list away.

### Board response

`GetBoardResponse.CanChange` (`bool`) is `Decision.CallerLevel is Member or Admin`, read from the scoped `ResourceAuthorizationContext` in `GetBoardHandler`. On a retrospective board, the level is the one on the parent board (existing behaviour of the authorizer).

### Client

- **Pure rules** in `Harmony.Client.Infrastructure`, unit-tested:
  - `BoardListCategories.IsOnlyOpenDoneList(list, lists)`
  - `CanArchive(list, lists)`
  - `CanChangeTo(list, category, lists)`
- **`ColorHelper` gains:**
  - `GetCategoryColor`: `Color.Default`, `Info`, `Success`.
  - `GetCategoryIcon`: `Icons.Material.Outlined.RadioButtonUnchecked`, `Icons.Material.Filled.Contrast` (half-filled), `Icons.Material.Filled.CheckCircle`.
  - `GetCategoryName`: "To Do", "In Progress", "Done".
  - `GetBoardListColor` uses the new colours.
- **A shared `ListStatusChip` component** (title, colour, icon, tooltip and `aria-label` = category name) is used by the sprint view, the work items, the issue view's status select items and the child issues table.
- **The sprint view** loads the board's lists with the existing `IBoardListManager.GetBoardListsAsync`, so the sprint cards query keeps its shape.

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Core/Harmony.Application/Features/Cards/CardCompletion.cs` | new | The one completion rule (FR-701 to FR-703, NFR-701). |
| `src/Core/Harmony.Application/Contracts/Services/Management/PlacedCards.cs` | new | Which cards a bulk move made enter Done, for the email after the save. |
| `src/Core/Harmony.Application/Contracts/Services/Management/ICardService.cs` | modify | Return `IResult<PlacedCards>` from `MoveCardsToSprint`, `ReactivateCards`, `AddCardToSprint`. |
| `src/Infrastructure/Harmony.Infrastructure/Services/Management/CardService.cs` | modify | `TimeProvider`; source lists included; target list category read; rule applied in the four methods. |
| `src/Core/Harmony.Application/Features/Cards/Commands/MoveCard/MoveCardCommandHandler.cs` | modify | Rule before the move, one save, email after; `IBoardListRepository` and `TimeProvider` injected. |
| `.../Cards/Commands/CreateCard/CreateCardCommandHandler.cs`, `.../CreateChildIssue/CreateChildIssueCommandHandler.cs` | modify | Rule on the new card; email after the save; `IBoardListRepository`, `TimeProvider`. |
| `.../Cards/Commands/CreateSprintIssue/CreateSprintIssueCommandHandler.cs`, `.../MoveToSprint/MoveToSprintCommandHandler.cs`, `.../ReactivateCards/ReactivateCardsCommandHandler.cs` | modify | Read `PlacedCards`; publish one email per entered card; `INotificationsPublisher` injected. |
| `src/Core/Harmony.Application/Features/Sprints/Commands/CompleteSprint/CompleteSprintCommandHandler.cs` | modify | Adapt to the `PlacedCards` return type only. |
| `src/Services/Harmony.Api/Services/gRPC/CardService.cs` | modify | gRPC move: include list, rule, email after save (FR-706). |
| `src/Core/Harmony.Domain/Entities/BoardList.cs` | modify | `BoardListCardStatus CardStatus` (not nullable). |
| `src/Core/Harmony.Domain/Extensions/CacheDomainExtensions.cs` | modify | Shared cache JSON options get a converter that reads a `null` list category written before the upgrade as `TODO`. |
| `src/Core/Harmony.Domain/Extensions/NullAsTodoCategoryConverter.cs` | new | That converter (`JsonConverter<BoardListCardStatus>`). |
| `src/Core/Harmony.Application/DTO/BoardListDto.cs`, `Features/Lists/Queries/GetBoardLists/GetBoardListResponse.cs` | modify | `CardStatus` not nullable. |
| `src/Infrastructure/Harmony.Persistence.Migrations.SqlServer/HarmonyContextMigrations/*_MakeBoardListCategoryRequired.cs` (+ Designer, snapshot) | new | Generated with `dotnet ef migrations add MakeBoardListCategoryRequired` (docs/migrations.md); `Up` hand-edited to run the `UPDATE` first and drop the generated `defaultValue`. Snapshot never hand-edited. |
| `src/Infrastructure/Harmony.Persistence.Migrations.PostgreSql/HarmonyContextMigrations/*_MakeBoardListCategoryRequired.cs` (+ Designer, snapshot) | new | Same for PostgreSQL. |
| `src/Infrastructure/Harmony.Infrastructure/Seed/DatabaseWorkspaceSeeder.cs` | modify | TODO `TODO`, IN PROGRESS and TESTING `IN_PROGRESS`; seeded Done cards get `DateCompleted` from an injected `TimeProvider`. |
| `src/Core/Harmony.Application/Contracts/Repositories/IBoardListRepository.cs`, `src/Infrastructure/Harmony.Infrastructure/Repositories/BoardListRepository.cs` | modify | `CountOpenDoneLists(Guid boardId, Guid exceptListId)`. |
| `src/Core/Harmony.Application/Features/Lists/Commands/CreateList/CreateListCommand.cs`, `CreateListCommandHandler.cs` | modify | Optional category, FR-711 to FR-713. |
| `src/Core/Harmony.Application/Features/Lists/Commands/UpdateListCategory/UpdateListCategoryCommand.cs`, `UpdateListCategoryCommandHandler.cs`, `UpdateListCategoryResponse.cs` | new | Change category (FR-713 to FR-717, FR-719, FR-720). |
| `src/Core/Harmony.Application/Features/Lists/ListCategoryMessages.cs` | new | Refusal and success texts. |
| `src/Core/Harmony.Application/Features/Lists/Commands/UpdateListStatus/UpdateListStatusCommandHandler.cs` | modify | Board lock, FR-718, cache and publish after commit. |
| `src/Services/Harmony.Api/Controllers/Management/BoardListsController.cs` | modify | `PUT {id:guid}/category`. |
| `src/Core/Harmony.Application/Notifications/BoardListCategoryChangedMessage.cs`, `src/Core/Harmony.Application/Events/BoardListCategoryChangedEvent.cs` | new | SignalR message and client event. |
| `src/Core/Harmony.Domain/Enums/NotificationType.cs` | modify | Append `BoardListCategoryChanged`. |
| `src/Core/Harmony.Application/Contracts/Services/Hubs/IHubClientNotifierService.cs`, `src/Services/Harmony.SignalR/Services/HubClientNotifierService.cs`, `src/Services/Harmony.SignalR/Services/Hosted/PushNotificationsConsumerHostedService.cs` | modify | Route the new message to the board group. |
| `src/Shared/Harmony.Shared/Constants/Application/ApplicationConstants.cs` | modify | `SignalR.OnBoardListCategoryChanged`. |
| `src/Core/Harmony.Application/Features/Boards/Queries/Get/GetBoardResponse.cs`, `GetBoardHandler.cs` | modify | `CanChange` (FR-732). |
| `src/Web/Harmony.Client.Infrastructure/Helper/ColorHelper.cs` | modify | Category colour, icon, name. |
| `src/Web/Harmony.Client.Infrastructure/Models/Board/BoardListCategories.cs` | new | Pure UI rules (FR-733). |
| `src/Web/Harmony.Client.Infrastructure/Managers/Project/IBoardListManager.cs`, `BoardListManager.cs`, `Routes/BoardListEndpoints.cs` | modify | `UpdateListCategoryAsync`, route `GetListCategory(id)`. |
| `src/Web/Harmony.Client.Infrastructure/Managers/SignalR/IHubSubscriptionManager.cs`, `HubSubscriptionManager.cs` | modify | `OnBoardListCategoryChanged`. |
| `src/Web/Harmony.Client.Infrastructure/Store/Kanban/IKanbanStore.cs`, `KanbanStore.cs` | modify | `UpdateBoardListCategory`, `CanChange`. |
| `src/Web/Harmony.Client/Shared/Components/ListStatusChip.razor` | new | Title with colour, icon, tooltip, accessible name (FR-741, NFR-705). |
| `src/Web/Harmony.Client/Shared/Modals/CreateBoardListModal.razor(.cs)` | modify | Category select, To Do preselected (FR-731). |
| `src/Web/Harmony.Client/Pages/Management/Board.razor(.cs)` | modify | Header chip replaces the "considered as DONE" icon; menu "Change category" for `CanChange`; archive and change disabled per FR-733; nothing on Retrospective; SignalR handler. |
| `src/Web/Harmony.Client/Pages/Management/Sprint.razor(.cs)`, `WorkItems.razor(.cs)`, `Shared/Modals/EditCardModal.razor(.cs)` | modify | `ListStatusChip` (FR-741). |
| `tests/Harmony.Application.UnitTests/Features/Cards/CardCompletionTests.cs` | new | Rule table. |
| `tests/Harmony.Application.UnitTests/Features/Cards/MoveCardCommandHandlerCharacterizationTests.cs`, `MoveCardCommandHandlerTests.cs` | modify | New constructor arguments; three `_KnownIssue` tests renamed to the new rule; traits added. |
| `tests/Harmony.Application.UnitTests/Features/Cards/PlacementEmailTests.cs` | new | Create card, create child issue, create sprint issue, move to sprint, reactivate: date on the new card, one email per entered card, none on failure. |
| `tests/Harmony.Application.UnitTests/Features/Cards/CreateChildIssueCommandHandlerCharacterizationTests.cs` | modify | New constructor arguments only. |
| `tests/Harmony.Application.UnitTests/Features/Sprints/CompleteSprintCommandHandler*Tests.cs` | modify | Substitutes return `PlacedCards`. |
| `tests/Harmony.Application.UnitTests/Features/Lists/CreateListCommandHandlerTests.cs`, `UpdateListCategoryCommandHandlerTests.cs`, `UpdateListStatusCommandHandlerTests.cs` | new | Refusals, order of checks, no publish on refusal, publish after commit. |
| `tests/Harmony.Application.UnitTests/Caching/BoardListCacheTests.cs` | new | A cached list with `"CardStatus":null` reads as `TODO`. |
| `tests/Harmony.Application.UnitTests/Dispatch/RequestInventoryTests.cs`, `docs/features/46-replace-automapper/request-types-develop.txt` | modify | One request type more (96 to 97). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/ServiceFactory.cs`, `SprintLifecycleRequest.cs`, `TestData.cs`, `TestBoard.cs` | modify | `CardService` gets the clock; `ListAsync` category becomes `BoardListCardStatus category = TODO`. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/ListRequest.cs`, `CardPlacementRequest.cs` | new | One request each: own context and connection (`BackendId`), real list handlers / real move card handler over real repositories, `BoardLock`, `RecordingNotificationsPublisher`, fixed clock. |
| `tests/Harmony.Infrastructure.IntegrationTests/Migrations/BoardListCategoryMigrationTests.cs` | new | FR-721, NFR-704. |
| `tests/Harmony.Infrastructure.IntegrationTests/Services/CardServiceMoveTests.cs` | modify | Rule through the real service on both providers. |
| `tests/Harmony.Infrastructure.IntegrationTests/Cards/MoveCardCompletionTests.cs` | new | FR-701, FR-703, FR-707 (failure forced) on both providers. |
| `tests/Harmony.Infrastructure.IntegrationTests/Lists/ListCategoryTests.cs`, `ListCategoryRaceTests.cs` | new | FR-714 to FR-720, NFR-703. |
| `tests/Harmony.Infrastructure.IntegrationTests/Sprints/CompleteSprintTests.cs` | modify | FR-722. |
| `tests/Harmony.Infrastructure.UnitTests/Services/Management/CardServiceBacklogReorderTests.cs`, `CardServiceSearchWorkspaceCardsTests.cs` | modify | New `CardService` constructor argument only. |
| `tests/Harmony.Infrastructure.UnitTests/Services/Management/SprintServiceSprintReportsCharacterizationTests.cs` | modify | FR-723. |
| `tests/Harmony.Notifications.UnitTests/Harmony.Notifications.UnitTests.csproj`, `Email/CardCompletedNotificationServiceTests.cs` | new | FR-724: no Notifications test project exists. Same packages as `Harmony.Automations.UnitTests` (xunit.v3, coverlet.MTP, NSubstitute, Shouldly); no new package. |
| `Harmony.slnx` | modify | Add the new test project. |
| `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` | modify | `\| api/BoardLists/{id:guid}/category \| PUT \| resource \| refused \| refused \| - \| access=change; id=list \|` after the `/title` line. |
| `tests/Harmony.Api.IntegrationTests/Authorization/MatrixFileTests.cs`, `MatrixCheckTests.cs`, `MatrixRowsTests.cs` | modify | Pinned counts for one new change endpoint (see T8). |
| `tests/Harmony.Api.IntegrationTests/Lists/ListCategoryApiTests.cs` | new | HTTP status of every refusal, board load after a change, `CanChange`. |
| `tests/Harmony.Api.IntegrationTests/Grpc/MoveCardToListTests.cs` | new | FR-706 through the real gRPC service in the Api host. |
| `tests/Harmony.Client.Infrastructure.UnitTests/Models/BoardListCategoriesTests.cs`, `Helper/ColorHelperCategoryTests.cs` | new | FR-733, FR-741, NFR-705. |
| `tests/Harmony.Client.Infrastructure.UnitTests/Mapping/ClientMappingOutputTests.cs`, `tests/Harmony.Application.UnitTests/Mapping/*` | modify | Only if the non-nullable `CardStatus` changes a pinned mapping output; values stay the same. |
| `docs/roadmap.md`, `CHANGELOG.md`, `docs/adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md` | modify | R-18 status; Unreleased notes (upgrade, UTC dates, email no longer repeated); follow-up for Flagged concern 1. |
| harmony-docs `guide/boards/board-lists.md`, `guide/scrum/create.md` | modify | User guide, own branch and PR in that repository. |

Shared hot spots:

- both migration snapshots
- `NotificationType.cs`
- `ApplicationConstants.cs`
- `authorization-matrix.md` and the three count tests
- `request-types-develop.txt`
- `Harmony.slnx`

No `Directory.Packages.props` change and no new NuGet package. `ServiceCollectionExtensions` needs no change: `TimeProvider` and every injected type are already registered in the Api.

## Tasks

Tasks run in order. `[P]` marks a task that touches no file used by another `[P]` task, so it can run in a parallel session. Each task starts with a failing test that proves it. Unless noted, tests run on both providers with `[BothProviders]`.

- [ ] **T1** Completion rule - covers FR-701, FR-702, FR-703, NFR-701 - files: `CardCompletion.cs`, `CardCompletionTests.cs`. Proof (red: does not compile):
  - `Apply_NotInDoneToDone_SetsUtcNowAndReturnsTrue` [FR-701, NFR-701]. Asserts `Kind == Utc` and equality to the tick.
  - `Apply_BacklogOrNewToDone_SetsUtcNowAndReturnsTrue` [FR-701]
  - `Apply_DoneToNotDone_ClearsAndReturnsFalse` [FR-702]
  - `Apply_NotDoneToNotDone_LeavesEmpty` [FR-702]
  - `Apply_DoneToDone_KeepsDate` [FR-703]
  - `Apply_DoneToDoneWithoutDate_StaysEmpty` [FR-703]

- [ ] **T2** Category required: entity, DTOs, migration, cache, seeder - covers FR-721, NFR-704, FR-714 (no null) - files: `BoardList.cs`, `BoardListDto.cs`, `GetBoardListResponse.cs`, `CacheDomainExtensions.cs`, `NullAsTodoCategoryConverter.cs`, both migrations and snapshots, `DatabaseWorkspaceSeeder.cs`, `ColorHelper.cs` and `Board.razor` (compile fixes for `.HasValue` only), `TestData.cs`, `TestBoard.cs`, `Fixtures.cs` (if it sets a category), `BoardListCategoryMigrationTests.cs`, `BoardListCacheTests.cs`.
  - First write the migration test against the current model: it fails, because no migration makes the column required.
  - Then change the entity and generate the migrations per docs/migrations.md. Edit each `Up` to `Sql("UPDATE ... SET CardStatus = 0 WHERE CardStatus IS NULL")` (quoted per provider) before `AlterColumn(nullable: false)`, and remove the generated `defaultValue` (spec: no default constraint).
  - Proof:
    - `BoardListCategoryMigrationTests.Migrate_ListsWithAndWithoutCategory_EmptyBecomesTodoOthersKept` [FR-721]:
      1. Migrate to the migration before.
      2. Insert lists `TODO`, `IN_PROGRESS`, `DONE` and `NULL`, and cards with local-time and UTC completion dates, with plain SQL.
      3. Migrate to the end.
      4. Assert the categories, unchanged completion dates, and that an `INSERT` with `NULL` category now fails.
    - `BoardListCategoryMigrationTests.Migrate_TenThousandLists_CompletesAndLogsTheDuration` [NFR-704]: one set-based `INSERT` per provider (`generate_series` / cross join of `sys.all_objects`); `Stopwatch` duration written with `TestContext.Current.SendDiagnosticMessage`; no time assertion (not a CI gate).
    - `MigrationTests.HarmonyContext_Model_HasNoPendingModelChanges` stays green; gains `[Trait("Requirement","FR-721")]`.
    - `BoardListCacheTests.Deserialize_CachedListWithNullCategory_ReadsTodo` [FR-721]: a board-lists entry cached before the upgrade still loads.
    - `BoardListCacheTests.SerializeLists_RoundTripsEachCategory` [FR-714].

- [ ] **T3** Move card applies the rule in one save - covers FR-701 to FR-705, FR-707, NFR-701 - files: `MoveCardCommandHandler.cs`, `MoveCardCommandHandlerCharacterizationTests.cs`, `MoveCardCommandHandlerTests.cs`, `Harness/CardPlacementRequest.cs`, `Cards/MoveCardCompletionTests.cs`. Proof:
  - Characterization tests (unit, fixed `TimeProvider` substitute, `IBoardListRepository` substitute serving the three lists), renamed from `_KnownIssue`:
    - `Handle_IntoDoneList_DateCompletedIsUtcNow` [FR-701, NFR-701] (was `..._DateCompletedIsServerLocalTime_KnownIssue`).
    - `Handle_ReorderInsideDone_KeepsDateCompletedAndSendsNoEmail` [FR-703, FR-705] (was `..._ResetsDateCompletedAndResendsTheEmail_KnownIssue`).
    - `Handle_ChildIssueWithoutPositionIntoDone_SetsDateCompletedAndSendsTheEmail` [FR-701, FR-704] (was `..._SetsNoDateCompleted_KnownIssue`).
  - Existing tests that gain traits: `Handle_IntoDoneList_SetsDateCompletedAndSendsTheCompletedEmail` [FR-701, FR-704]; `Handle_OutOfDoneList_ClearsDateCompleted` [FR-702]; `Handle_PositionCardFails_FailsWithoutNotifications` [FR-707].
  - New unit tests:
    - `Handle_BetweenTwoDoneLists_KeepsDateAndSendsNoEmail` [FR-703, FR-705]
    - `Handle_DoneWithoutDateReordered_StaysEmpty` [FR-703]
    - `Handle_OutOfDoneToTodo_SendsNoEmail` and `Handle_TodoToInProgress_SendsNoEmail` [FR-705]
    - `Handle_IntoDone_PublishesAfterTheMoveIsSaved` [FR-704]: `Received.InOrder`, `PositionCard` before `PublishEmailNotificationAsync`.
    - `Handle_IntoDone_SavesOnce` [FR-701]: no `_cardRepository.Update` after `PositionCard`.
    - `Handle_OutAndBackIn_PublishesTwice` [FR-704].
  - Integration (real handler and repositories):
    - `MoveCardCompletionTests.Move_IntoTeamAddedDoneList_StoresUtcDateOnce` [FR-701]
    - `MoveCardCompletionTests.Reorder_InsideDone_KeepsStoredDate` [FR-703]
    - `MoveCardCompletionTests.Move_FailsAtTheDatabase_KeepsDateAndPublishesNothing` [FR-707]: `FailOnWriteInterceptor("Cards")`; the card's stored date is unchanged and `RecordingNotificationsPublisher` is empty.

- [ ] **T4** Card service moves and the handlers that call them - covers FR-701, FR-702, FR-703, FR-704, FR-707 - files: `PlacedCards.cs`, `ICardService.cs`, `CardService.cs`, `MoveToSprintCommandHandler.cs`, `ReactivateCardsCommandHandler.cs`, `CreateSprintIssueCommandHandler.cs`, `CompleteSprintCommandHandler.cs` (return type only), `DeleteSprintCommandHandler.cs` (only if it reads the changed return), `CardServiceMoveTests.cs`, `ServiceFactory.cs`, `SprintLifecycleRequest.cs`, `CardServiceBacklogReorderTests.cs`, `CardServiceSearchWorkspaceCardsTests.cs`, `CompleteSprintCommandHandler*Tests.cs`, `PlacementEmailTests.cs`.
  - First pin today's behaviour (`MoveCardsToSprint_AppendsAfterListMaximum_StatusActive` and the others stay green). Then write the red tests:
    - `CardServiceMoveTests.MoveCardsToSprint_IntoDoneList_SetsDateAndReportsEnteredDone` [FR-701]
    - `CardServiceMoveTests.MoveCardsToSprint_FromDoneToTodo_ClearsDate` [FR-702]
    - `CardServiceMoveTests.ReactivateCards_ArchivedInTodoIntoDone_SetsDate` [FR-701]
    - `CardServiceMoveTests.ReactivateCards_IntoTheDoneListItWasArchivedIn_KeepsDateAndReportsNothing` [FR-703]
    - `CardServiceMoveTests.AddCardToSprint_InDoneList_SetsDateAndReportsEnteredDone` [FR-701]
    - `CardServiceMoveTests.MoveCardsToBacklog_FromDone_ClearsDate` [FR-702] (existing behaviour, now through the rule)
  - `PlacementEmailTests` (unit, handlers with substitutes):
    - `MoveToSprint_TwoEnteredDone_PublishesTwoEmailsAfterTheMove` [FR-704]
    - `Reactivate_OneEnteredDone_PublishesOneEmail` [FR-704]
    - `CreateSprintIssue_InDoneList_PublishesOneEmail` [FR-704]
    - `MoveToSprint_ServiceFails_PublishesNothing` [FR-707]

- [ ] **T5** Create card and create child issue - covers FR-701, FR-704 - files: `CreateCardCommandHandler.cs`, `CreateChildIssueCommandHandler.cs`, `CreateChildIssueCommandHandlerCharacterizationTests.cs`, `PlacementEmailTests.cs`. Proof (unit; the card passed to `CreateAsync` is captured):
  - `CreateCard_InDoneList_StoresUtcDateAndPublishesOneEmailAfterSave` [FR-701, FR-704]
  - `CreateCard_InTodoList_NoDateNoEmail` [FR-702]
  - `CreateChildIssue_InDoneList_StoresUtcDateAndPublishesOneEmailAfterSave` [FR-701, FR-704]
  - `CreateCard_SaveFails_PublishesNothing` [FR-707]

- [ ] **T6** gRPC move - covers FR-706 - files: gRPC `CardService.cs`, `tests/Harmony.Api.IntegrationTests/Grpc/MoveCardToListTests.cs`. The test resolves the gRPC service from the Api host's scope (`ActivatorUtilities.CreateInstance`) and calls `MoveCardToList` with a null `ServerCallContext`; it uses the host's `TestClock` and `RecordingNotificationsPublisher`. Proof:
  - `MoveCardToList_ParentIntoDone_SetsDateAndPublishesOneEmail` [FR-706]
  - `MoveCardToList_ParentDoneToAnotherDone_KeepsDateAndPublishesNothing` [FR-706, FR-703]

- [ ] **T7** Create list with a category - covers FR-711, FR-712, FR-713, NFR-702 - files: `CreateListCommand.cs`, `CreateListCommandHandler.cs`, `ListCategoryMessages.cs`, `CreateListCommandHandlerTests.cs`, `ListCategoryApiTests.cs`. Proof:
  - `CreateListCommandHandlerTests.Handle_DoneOnScrumBoard_StoresDone` [FR-711]
  - `CreateListCommandHandlerTests.Handle_NoCategory_StoresTodo` [FR-711, FR-712]: Retrospective board too.
  - `CreateListCommandHandlerTests.Handle_CategoryOnRetrospectiveBoard_RefusesWithConflictAndCreatesNothing` [FR-712, NFR-702]
  - `CreateListCommandHandlerTests.Handle_UnknownCategory_InputRefusal` [FR-713, NFR-702]
  - `ListCategoryApiTests.CreateList_CategoryOnRetrospective_Returns409` [FR-712, NFR-702]
  - `ListCategoryApiTests.CreateList_Category7_Returns200WithSucceededFalse` [FR-713, NFR-702]

- [ ] **T8** Change category endpoint and live update - covers FR-713, FR-714, FR-715, FR-716, FR-717, FR-719, FR-720, NFR-702, NFR-706 - files: `UpdateListCategoryCommand.cs`, `UpdateListCategoryCommandHandler.cs`, `UpdateListCategoryResponse.cs`, `IBoardListRepository.cs`, `BoardListRepository.cs`, `BoardListsController.cs`, `BoardListCategoryChangedMessage.cs`, `BoardListCategoryChangedEvent.cs`, `NotificationType.cs`, `IHubClientNotifierService.cs`, `HubClientNotifierService.cs`, `PushNotificationsConsumerHostedService.cs`, `ApplicationConstants.cs`, `authorization-matrix.md`, `MatrixFileTests.cs`, `MatrixCheckTests.cs`, `MatrixRowsTests.cs`, `RequestInventoryTests.cs`, `request-types-develop.txt`, `UpdateListCategoryCommandHandlerTests.cs`, `Harness/ListRequest.cs`, `Lists/ListCategoryTests.cs`, `ListCategoryApiTests.cs`.
  - Pinned counts change with the new endpoint, each test gaining `NFR-706`:
    - `MatrixFile_Counts_PerRequiredAccess`: resource 81 to 82, change 44 to 45.
    - `Discovery_TestHost_FindsOneEndpointPerControllerAction`: 106 to 107.
    - `RoleRows_PerRuleCountsMatchSpec`: Observer, Public reader and Workspace insider 70 to 71; Board Member 47 to 48; total 268 to 272.
    - `RequestInventoryTests`: 96 to 97.
  - Proof:
    - `UpdateListCategoryCommandHandlerTests`:
      - `Handle_MissingOrUnknownValue_InputRefusalWithoutLock` [FR-713, NFR-702]
      - `Handle_RetrospectiveBoard_Conflict` [FR-716, NFR-702]
      - `Handle_OnlyOpenDoneListToTodo_Conflict` [FR-717, NFR-702]
      - `Handle_SameCategory_SucceedsWithoutWriteOrPublish` [FR-719]
      - `Handle_Refusal_PublishesNothingAndDoesNotCommit` [FR-720]
      - `Handle_Refusal_ReturnsLocalizedMessage` [NFR-702]
    - `ListCategoryTests` (integration):
      - `Change_TodoToInProgress_StoredAndReturnedByBoardListsQuery` [FR-714]
      - `Change_ArchivedList_Stored` [FR-714]
      - `Change_ToDone_IssuesKeepNoDateAndNoEmail` [FR-715]
      - `Change_DoneToTodoWithAnotherOpenDone_IssueKeepsDate` [FR-715]
      - `Change_OnlyOpenDoneWithArchivedDone_Conflict` [FR-717]
      - `Change_SecondOpenDoneExists_Succeeds` [FR-717]
      - `Change_Stored_PublishesCategoryChangedAfterCommit` [FR-720]: `RecordingNotificationsPublisher(inTransaction)` records `false`.
    - `ListCategoryApiTests`:
      - `ChangeCategory_ThenBoardLoad_ReturnsNewCategory` [FR-714]: covers the cached board.
      - `ChangeCategory_Retrospective_Returns409` [FR-716, NFR-702]
      - `ChangeCategory_LastOpenDone_Returns409` [FR-717, NFR-702]
      - `ChangeCategory_NoValue_Returns200WithSucceededFalse` [FR-713, NFR-702]
    - The matrix line makes the existing #27 rules (FR-020, FR-030, FR-205, FR-214, FR-220, FR-221, FR-223) cover the action [NFR-706].

- [ ] **T9** Archive or delete keeps one open Done list, and races - covers FR-718, NFR-702, NFR-703 - files: `UpdateListStatusCommandHandler.cs`, `UpdateListStatusCommandHandlerTests.cs`, `Harness/ListRequest.cs`, `Lists/ListCategoryTests.cs`, `Lists/ListCategoryRaceTests.cs`, `ListCategoryApiTests.cs`. The race tests are written first (red: the archive takes no lock, so the second request never waits). Each test pauses the first request at its first write with `PauseAtFirstWriteInterceptor("BoardLists")`. It waits for the second request on the board row with `LockWaitProbe`, then releases the first. Proof:
  - `UpdateListStatusCommandHandlerTests`:
    - `Handle_ArchiveOnlyOpenDone_Conflict` [FR-718, NFR-702]
    - `Handle_DeleteOnlyOpenDone_Conflict` [FR-718]
    - `Handle_Refusal_PublishesNothing` [FR-718]
  - `ListCategoryTests.Archive_SecondOpenDoneExists_Succeeds` [FR-718]
  - `ListCategoryApiTests.ArchiveList_LastOpenDone_Returns409` [FR-718, NFR-702]
  - `ListCategoryRaceTests` [NFR-703], each asserting `SecondWaited`, one success, one `ShouldBeConflict`, and one open Done list left:
    - `ArchiveAndArchive_LastTwoDoneLists_OneRefused`
    - `ChangeAndArchive_LastTwoDoneLists_OneRefused`
    - `ChangeAndChange_LastTwoDoneLists_OneRefused`
  - `ListCategoryRaceTests.Change_LockWaitTimesOut_FailsAndStoresNothing` [NFR-703], as in #56.

- [ ] **T10** [P] Sprint completion, burndown and the Notifications service - covers FR-722, FR-723, FR-724 - files: `CompleteSprintTests.cs`, `CardRepositoryTests.cs` (trait only), `SprintServiceSprintReportsCharacterizationTests.cs`, `tests/Harmony.Notifications.UnitTests/*`, `Harmony.slnx`. These prove existing behaviour, so they may pass at once. Each is shown red by temporarily breaking the line it guards (logged in the Red-first evidence section), as #56 did. Proof:
  - `CompleteSprintTests.Complete_IssuesInTeamAddedAndArchivedDoneLists_StayAndOnlyTodoMoves` [FR-722]
  - `CardRepositoryTests.GetPendingSprintCards_ArchivedAndDoneIssues_AreExcluded` gains [FR-722]
  - `SprintServiceSprintReportsCharacterizationTests.GetSprintReports_IssueInTeamAddedDoneList_BurnsDownOnItsCompletionDay` [FR-723]
  - `SprintServiceSprintReportsCharacterizationTests.GetSprintReports_IssueLeftDone_NotSubtracted` [FR-723]
  - `CardCompletedNotificationServiceTests.Notify_IssueInTeamAddedDoneList_EmailsOptedInMembers` [FR-724]: generated gRPC clients substituted through their protected constructors; `AsyncUnaryCall` built from completed tasks; `IEmailService` substituted.
  - `CardCompletedNotificationServiceTests.Notify_IssueNoLongerDone_SendsNothing` [FR-724]

- [ ] **T11** Board response tells the client whether the caller can change - covers FR-732 (Observer) - files: `GetBoardResponse.cs`, `GetBoardHandler.cs`, `ListCategoryApiTests.cs`. Proof:
  - `GetBoard_Member_CanChangeTrue` [FR-732]
  - `GetBoard_Observer_CanChangeFalse` [FR-732]
  - `GetBoard_PublicReader_CanChangeFalse` [FR-732]

- [ ] **T12** Client - covers FR-731, FR-732, FR-733, FR-734, FR-741, NFR-705 - files: `ColorHelper.cs`, `BoardListCategories.cs`, `IBoardListManager.cs`, `BoardListManager.cs`, `BoardListEndpoints.cs`, `IHubSubscriptionManager.cs`, `HubSubscriptionManager.cs`, `IKanbanStore.cs`, `KanbanStore.cs`, `ListStatusChip.razor`, `CreateBoardListModal.razor(.cs)`, `Board.razor(.cs)`, `Sprint.razor(.cs)`, `WorkItems.razor(.cs)`, `EditCardModal.razor(.cs)`, `BoardListCategoriesTests.cs`, `ColorHelperCategoryTests.cs`. Proof:
  - `BoardListCategoriesTests` [FR-733]:
    - `IsOnlyOpenDoneList_OneOpenDone_True`
    - `CanArchive_OnlyOpenDone_False`
    - `CanChangeTo_OnlyOpenDoneToTodo_False`
    - `CanChangeTo_TwoOpenDone_True`
    - `CanArchive_ArchivedDoneDoesNotCount_False`
  - `ColorHelperCategoryTests`:
    - `Category_EachHasColourIconAndName` [FR-741]: grey/empty circle/"To Do", and so on.
    - `Category_IconsAndNamesDiffer` [NFR-705]
  - Manual run in `/sdlc-verify` (AppHost, seeded data):
    - Create a Done list from the dialog [FR-731].
    - Header chips appear; a Member sees "Change category" and an Observer does not [FR-732].
    - Archive and change are disabled on the only open Done list, and enabled after a second list is made Done [FR-733].
    - A Retrospective board shows no category [FR-734].
    - A second browser updates live [FR-720].
    - The sprint view, work items, issue status select and child issues table show coloured chips with tooltips; a screen reader reads the name [FR-741, NFR-705].

- [ ] **T13** [P] Documentation - covers the spec's Rollout and Communication - files: `docs/roadmap.md`, `CHANGELOG.md`, the ADR 2026-12-08 follow-up, harmony-docs `guide/boards/board-lists.md` and `guide/scrum/create.md` (own branch and PR). Proof: review; the harmony-docs PR link goes in this PR's body.
  - The Unreleased notes say:
    - lists without a category become To Do; re-mark your own Done lists;
    - older completion dates may be in server local time;
    - the completed email is no longer repeated on reorders;
    - bulk moves into Done now send it (Flagged concern 5).

T10 and T13 share no file with each other. Every other task depends on T1 and T2.

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-701 | T1, T3, T4, T5 | `CardCompletionTests.Apply_NotInDoneToDone_...`, `Handle_IntoDoneList_DateCompletedIsUtcNow`, `MoveCardCompletionTests.Move_IntoTeamAddedDoneList_...`, `CardServiceMoveTests.MoveCardsToSprint_IntoDoneList_...`, `CreateCard_InDoneList_...` |
| FR-702 | T1, T3, T4 | `Apply_DoneToNotDone_...`, `Handle_OutOfDoneList_ClearsDateCompleted`, `MoveCardsToSprint_FromDoneToTodo_ClearsDate` |
| FR-703 | T1, T3, T4, T6 | `Apply_DoneToDone_KeepsDate`, `Handle_ReorderInsideDone_KeepsDateCompletedAndSendsNoEmail`, `Handle_BetweenTwoDoneLists_...`, `ReactivateCards_IntoTheDoneListItWasArchivedIn_...` |
| FR-704 | T3, T4, T5 | `Handle_IntoDone_PublishesAfterTheMoveIsSaved`, `Handle_OutAndBackIn_PublishesTwice`, `MoveToSprint_TwoEnteredDone_...` |
| FR-705 | T3 | `Handle_ReorderInsideDone_...SendsNoEmail`, `Handle_OutOfDoneToTodo_SendsNoEmail`, `Handle_TodoToInProgress_SendsNoEmail` |
| FR-706 | T6 | `MoveCardToListTests.*` |
| FR-707 | T3, T4, T5 | `Move_FailsAtTheDatabase_KeepsDateAndPublishesNothing`, `MoveToSprint_ServiceFails_PublishesNothing`, `CreateCard_SaveFails_PublishesNothing`, `Handle_PositionCardFails_FailsWithoutNotifications`; authorization refusal by the #27 rule FR-214 tests |
| FR-711 | T7 | `CreateListCommandHandlerTests.Handle_DoneOnScrumBoard_StoresDone`, `Handle_NoCategory_StoresTodo` |
| FR-712 | T7 | `Handle_CategoryOnRetrospectiveBoard_...`, `CreateList_CategoryOnRetrospective_Returns409` |
| FR-713 | T7, T8 | `Handle_UnknownCategory_InputRefusal`, `Handle_MissingOrUnknownValue_...`, `ChangeCategory_NoValue_Returns200WithSucceededFalse` |
| FR-714 | T2, T8 | `Change_TodoToInProgress_...`, `Change_ArchivedList_Stored`, `ChangeCategory_ThenBoardLoad_ReturnsNewCategory` |
| FR-715 | T8 | `Change_ToDone_IssuesKeepNoDateAndNoEmail`, `Change_DoneToTodoWithAnotherOpenDone_IssueKeepsDate` |
| FR-716 | T8 | `Handle_RetrospectiveBoard_Conflict`, `ChangeCategory_Retrospective_Returns409` |
| FR-717 | T8 | `Handle_OnlyOpenDoneListToTodo_Conflict`, `Change_OnlyOpenDoneWithArchivedDone_Conflict`, `Change_SecondOpenDoneExists_Succeeds` |
| FR-718 | T9 | `Handle_ArchiveOnlyOpenDone_Conflict`, `Handle_DeleteOnlyOpenDone_Conflict`, `ArchiveList_LastOpenDone_Returns409` |
| FR-719 | T8 | `Handle_SameCategory_SucceedsWithoutWriteOrPublish` |
| FR-720 | T8, T12 | `Change_Stored_PublishesCategoryChangedAfterCommit`, `Handle_Refusal_PublishesNothingAndDoesNotCommit`; live update in the manual run |
| FR-721 | T2 | `Migrate_ListsWithAndWithoutCategory_EmptyBecomesTodoOthersKept`, `Deserialize_CachedListWithNullCategory_ReadsTodo` |
| FR-722 | T10 | `Complete_IssuesInTeamAddedAndArchivedDoneLists_StayAndOnlyTodoMoves`, `GetPendingSprintCards_ArchivedAndDoneIssues_AreExcluded` |
| FR-723 | T10 | `GetSprintReports_IssueInTeamAddedDoneList_...`, `GetSprintReports_IssueLeftDone_NotSubtracted` |
| FR-724 | T10 | `CardCompletedNotificationServiceTests.*` |
| FR-731 | T12 | manual run |
| FR-732 | T11, T12 | `GetBoard_Observer_CanChangeFalse`, `GetBoard_Member_CanChangeTrue`; manual run |
| FR-733 | T12 | `BoardListCategoriesTests.*` |
| FR-734 | T12 | manual run |
| FR-741 | T12 | `Category_EachHasColourIconAndName`; manual run |
| NFR-701 | T1, T3 | `Apply_NotInDoneToDone_SetsUtcNowAndReturnsTrue`, `Handle_IntoDoneList_DateCompletedIsUtcNow`; `grep -rn "DateTime.Now" src --include=*.cs` shows no completion-date write |
| NFR-702 | T7, T8, T9 | every refusal's handler test and Api test above |
| NFR-703 | T9 | `ListCategoryRaceTests.*` |
| NFR-704 | T2 | `Migrate_TenThousandLists_CompletesAndLogsTheDuration` |
| NFR-705 | T12 | `Category_IconsAndNamesDiffer`; manual screen-reader check |
| NFR-706 | T8 | matrix line; pinned count tests carry NFR-706 |

FR-731 and FR-734 have no automated test: the client has no Razor component test project. They are checked by hand in `/sdlc-verify`, as #56's FR-631 was.

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **Riskiest: changing the card moves every board view uses.** `CardService` moves and the move card handler change their loads and saves; a mistake breaks drag-and-drop or sprint moves. | Medium / high | T3 and T4 first keep the existing characterization and integration tests green. The new tests run on both providers through the real service. The move card handler only gains a read before the move and loses a save after it. |
| Board-lists cache in Redis holds `"CardStatus":null` after the upgrade, and System.Text.Json refuses `null` for a non-nullable enum, so every cached board load would fail. | High if unhandled / high | `NullAsTodoCategoryConverter` on the shared cache options; `Deserialize_CachedListWithNullCategory_ReadsTodo`. No manual Redis flush (NFR-704: no manual step). |
| The generated migration adds a default constraint, or alters before the update and fails on nulls. | Medium / upgrade blocked | `Up` hand-edited: explicit `UPDATE` first, no `defaultValue`. The migration test runs on both providers from the previous migration with null rows. `HasNoPendingModelChanges` guards the snapshot. |
| A neighbour of the move card handler (search index update, `CardMovedMessage` with `IsCompleted`) changes because the target list is now loaded up front. | Low / medium | The existing tests `Handle_ToAnotherList_PublishesCardMovedToNotifications` and `Handle_CardMovedToAnotherList_UpdatesTheBoardsSearchIndex` stay green; `LoadBoardListEntryAsync` stays as it is. |
| `PlacedCards` changes `ICardService` return types that the sprint lifecycle handlers use under the lock. | Medium / compile breaks only | Compile errors show every caller; #56's tests (`CompleteSprintTests`, `SprintLifecycleRaceTests`) must stay green. |
| Archive now takes the board lock: list archive waits behind sprint lifecycle actions on the same board. | Low / latency | Lock held only for the list reads and one write; the cache and SignalR are after commit. |
| Bulk moves into Done now send emails where none were sent (spec Flagged concern 5). | Certain / user-visible | Release note; the Notifications service already collapses repeats per issue within 10 seconds. |
| Placement actions do not take the board lock (spec Flagged concern 1). | Low / one request window | Accepted in the spec; ADR follow-up entry (T13). |
| Pinned count tests change (matrix, discovery, role rows, request inventory). | Certain / test-only | The new numbers are stated in T8, so a reviewer can check them; each test gains NFR-706. |
| A new test project (`Harmony.Notifications.UnitTests`) references a Web SDK project. | Low / build | `Harmony.Automations.UnitTests` already does the same with the same packages. |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| A `Card.MoveTo(list, now)` method on the entity | The domain is anemic everywhere else, and ADR 2026-11-30 rule 5 keeps rules out of the entity (#56 made the same choice). A static, pure function in Application is just as testable and has one call site per path. |
| An `ICardCompletionService` interface with one implementation | A single-implementation interface for a pure function; the static class needs no DI and the clock is passed in. |
| Publishing the completed email inside `CardService` | `CompleteSprint` and `DeleteSprint` call `CardService` inside the board lock; a publish there would break ADR 2026-12-08 rule 4. The handlers publish after the save instead, using `PlacedCards.EnteredDone`. |
| Handlers recompute "entered Done" by loading the cards themselves | Doubles the card loads; `CardService` already has both lists. |
| Flushing the board-lists cache on upgrade instead of a tolerant converter | A manual step (NFR-704 forbids one), and Redis survives the upgrade. |
| A sprint-cards contract change to carry the list category | The sprint page already knows the board; `GetBoardListsAsync` exists and keeps the contract unchanged. |
| An access-level call from the client instead of `CanChange` | A second request per board load for one boolean that the authorization step already computes. |
| Locking every placement action on the board row | Serializes all card edits on a board (spec Flagged concern 1). |

## Migration and rollback

- **Migration:** `MakeBoardListCategoryRequired` in both migrations projects, generated with `dotnet ef migrations add` (docs/migrations.md), with `Up` edited to:
  1. `UPDATE BoardLists SET CardStatus = 0 WHERE CardStatus IS NULL`, quoted per provider.
  2. `AlterColumn<int>("CardStatus", nullable: false)`, with no default.
- **What the migration touches:** no other column or table. Completion dates are untouched (FR-721).
- **When it runs:** at startup through `Database.Migrate()`, as every migration does.
- **Safety on existing data:** the `UPDATE` is set-based and idempotent. The alter is a metadata change plus a not-null check that takes a brief schema lock on `BoardLists`. NFR-704 measures 10,000 lists on each provider.
- **Mixed versions:** an old Api instance reading the not-null column still works (it maps to a nullable property). An old instance writing a list without a category would fail after the migration. Upgrades replace all Api instances, as for every migration; the release notes say so.
- **Rollback:**
  - Redeploy the previous release and run `Down`, which makes the column nullable again.
  - Data stays as migrated: former empty categories remain `TODO`, which the previous release treats the same as empty (only `DONE` was ever read).
  - Completion dates written in UTC by this release stay in UTC.
  - The new endpoint and SignalR message disappear with the release.
  - Cache entries written by this release always have a category, which the previous release reads fine.

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` - ends with `0 Error(s)`; code warnings not above `WARNING_BASELINE` in `.github/workflows/ci.yml`; no new NU19xx.
- Test: `dotnet test --solution Harmony.slnx` - all green.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` - all green (data layer, migration, races).
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` - all green (new action, matrix, gRPC move).
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit 0.
- Traceability: for every ID FR-701 to FR-707, FR-711 to FR-724, FR-732, FR-733, FR-741 and NFR-701 to NFR-706, `dotnet test --solution Harmony.slnx --filter-trait "Requirement=<ID>" --ignore-exit-code 8` and the integration and Api runs with the same filter give `total` above 0 across the three runs. FR-731 and FR-734 are manual.
- `grep -r "_KnownIssue" tests/Harmony.Application.UnitTests/Features/Cards/MoveCardCommandHandlerCharacterizationTests.cs` returns nothing.
- `grep -rn "DateTime.Now" src --include=*.cs | grep -i completed` returns nothing (NFR-701).
- Stability: `1..10 | % { dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true --filter-trait "Requirement=NFR-703"; if ($LASTEXITCODE) { throw "run $_ failed" } }` - 10 green runs.
- Run: `dotnet run --project src/Aspire/Harmony.AppHost`, gateway `/healthz/ready` 200, then the T12 manual checks.

## Red-first evidence

Filled in during `/sdlc-implement`.

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-12-30 | plan | `GetBoardResponse` gains `CanChange` (owner decision): the spec's API contract says the board query keeps its shape, but FR-732 needs the client to tell an Observer from a Member, and no existing field does. Additive; old clients ignore it. |
| 2026-12-30 | plan | FR-707's third scenario cites a #56 rule that refuses a move to sprint into a Completed sprint; no such rule exists. Proved instead by a failed move to sprint and a refused completion, which store no date and publish no email (owner decision). No new rule is added. |
