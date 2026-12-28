---
id: 56
title: Sprint lifecycle rules
artifact: plan
status: approved
owner: chsakell
approved-by: chsakell, 2026-12-28
created: 2026-12-28
spec: ./spec.md
---

# Plan: Sprint lifecycle rules

## Context

R-17 (#56). Today only the client knows the sprint lifecycle rules. An Idle sprint can be "completed", a completion with no destination leaves unfinished issues inside a Completed sprint, "new sprint" creates a sprint with no dates, a failed step crashes with a NullReferenceException and leaves half the changes stored, and nothing serializes two lifecycle actions on one board. The spec (approved: `sdlc:spec-approved` added by chsakell on 2026-12-28 on PR #59) moves the rules into the Api, saves each action as one board-locked transaction, adds `DELETE api/Sprints/{id}` and `Sprints.DateCompleted`, and makes the client follow the same rules.

## Approach

Each lifecycle handler (start, complete, edit, delete) follows [ADR 2026-12-08](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md) the same way spec #35 did. It runs input refusals first, then `await using` a transaction from a new `IBoardLock` (same shape as `IWorkspaceLock`, returning the existing `ILockedTransaction`). Under the lock it reads, checks its 409 rules in requirement-ID order, writes through the existing repositories (their `SaveChangesAsync` calls join the transaction) and commits. Any early return disposes the transaction without committing, which rolls everything back (FR-613). `WorkspaceLock`'s statement builder moves into a shared `OwningRowLock` helper, so `BoardLock` adds no second copy of the per-provider SQL. Completion stops dispatching `MoveToBacklogCommand`, `MoveToSprintCommand` and `CreateEditSprintCommand` through the mediator (spec Flagged concern 4). It calls `ICardService.MoveCardsToBacklog` / `MoveCardsToSprint` and `ISprintRepository.CreateAsync` directly. Two reasons: a nested `CreateEditSprintCommand` would try to open a second lock transaction on the same context, and `MoveCardsToSprint`'s eager `GetIssueTypesQuery` reads the cache inside the lock (ADR rule 4). That query becomes lazy (only for child cards, which completion and delete never move), so the Backlog and Sprint views behave as before. Rules stay in the handlers (ADR 2026-11-30 rule 5), refusals use `ResultCode.Conflict` (409) or a no-code failed result (input refusal), and the completion time comes from the `TimeProvider` the Api already registers (`Program.cs:89`). Tests reuse the R-03 and #35 harness: `[BothProviders]`, real handlers over real repositories with one `HarmonyContext` per request, the pause interceptor and the lock-wait probe.

### Handler shape (complete; start, edit and delete use the same frame)

1. `userId` check (existing message).
2. Input refusals, no lock: more than one destination (FR-633); `CreateNewSprint` without both dates or start after end (FR-606). `MoveToSprintId == Guid.Empty` counts as no destination.
3. `await using var tx = await _boardLock.BeginAsync(request.BoardId, ct)`. `BoardId` is written by the authorization step (`WritesOwningBoardTo`).
4. Under the lock, in order: sprint gone or not Active → 409 (FR-601). Existing destination gone, the same sprint, or Completed → 409 (FR-605). Unfinished issues and no destination → 409 (FR-602). Destination is a sprint, unfinished issues exist, and there is no open TODO/IN_PROGRESS list → 409 (FR-608). The destination list is the open TODO/IN_PROGRESS list with the lowest `Position`, from `IBoardRepository.GetBoardWithLists` (FR-609).
5. Writes: create the new sprint (Idle, request dates, generated name `<key> - Sprint <CountSprints+1>`; `CreateAsync` ≤ 0 → failure with its message, FR-613). Move the unfinished issues when there are any. Set `Status = Completed` and `DateCompleted = time.GetUtcNow().UtcDateTime`, then `Update`. A failed step returns its message without committing.
6. `await tx.CommitAsync()`, then return success. No cache, broker or mediator calls anywhere in the handler (NFR-603).

### Contract additions

```csharp
// Contracts/Persistence/IBoardLock.cs  (ILockedTransaction moves to its own file, same namespace)
public interface IBoardLock { Task<ILockedTransaction> BeginAsync(Guid boardId, CancellationToken cancellationToken); }

// CompleteSprintCommand
public DateTime? NewSprintStartDate { get; set; }
public DateTime? NewSprintEndDate { get; set; }
public Guid? ExistingDestinationId() => MoveToSprintId == Guid.Empty ? null : MoveToSprintId;   // method: not serialized
// Declare(): declaration.SameBoard(ResourceKind.Sprint, ExistingDestinationId());

// Features/Sprints/Commands/DeleteSprint/DeleteSprintCommand.cs : IRequest<Result<bool>>, IResourceRequest
//   Primary(Sprint, SprintId); WritesOwningBoardTo(...); RequiredAccess.Change
// ICardRepository: Task<List<Card>> GetSprintIssues(Guid sprintId);              // every status, no child issues
// IRetrospectiveRepository: Task<Retrospective?> GetBySprint(Guid sprintId);
```

Refusal texts are constants in a new `Features/Sprints/SprintLifecycleMessages.cs` (localizer keys, asserted by tests). Wording, final at T4-T7:

- Start: "Only an Idle sprint can be started"; "A sprint needs a start date and an end date to start".
- Complete: "Only an Active sprint can be completed"; "Choose another Idle or Active sprint of this board to move the issues to"; "Choose where to move the unfinished issues"; "The board has no TODO or IN PROGRESS list to move the issues to"; "Choose only one destination for the unfinished issues"; "The new sprint needs a start date and an end date, and its start date cannot be after its end date"; "The new sprint could not be created".
- Edit: "A completed sprint's dates cannot change"; "A running sprint's start date cannot change"; "A running sprint keeps its dates".
- Delete: "Only an Idle sprint can be deleted"; "Sprint deleted".
- All actions: "The sprint no longer exists" (409, for a sprint deleted while the request waited for the lock).

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Core/Harmony.Application/Contracts/Persistence/IBoardLock.cs` | new | Board lock contract (NFR-603). |
| `src/Core/Harmony.Application/Contracts/Persistence/ILockedTransaction.cs` | new | Moved out of `IWorkspaceLock.cs` because both locks return it; same namespace, no consumer changes. |
| `src/Core/Harmony.Application/Contracts/Persistence/IWorkspaceLock.cs` | modify | Loses `ILockedTransaction`. |
| `src/Infrastructure/Harmony.Infrastructure/Persistence/OwningRowLock.cs` | new | Shared Read Committed transaction plus the per-provider lock statement for any entity's `Id` row (code moved from `WorkspaceLock`). |
| `src/Infrastructure/Harmony.Infrastructure/Persistence/WorkspaceLock.cs` | modify | Delegates to `OwningRowLock<Workspace>`; behaviour and messages unchanged. |
| `src/Infrastructure/Harmony.Infrastructure/Persistence/BoardLock.cs` | new | `OwningRowLock<Board>`. |
| `src/Infrastructure/Harmony.Infrastructure/Extensions/ServiceCollectionExtensions.cs` | modify | `AddScoped<IBoardLock, BoardLock>()` next to `IWorkspaceLock`. |
| `src/Core/Harmony.Domain/Entities/Sprint.cs` | modify | `DateTime? DateCompleted`. |
| `src/Infrastructure/Harmony.Persistence/Configurations/SprintConfiguration.cs` | modify | `DateCompleted` optional. |
| `src/Infrastructure/Harmony.Persistence.Migrations.SqlServer/HarmonyContextMigrations/*_AddSprintDateCompleted.cs` (+ Designer, snapshot) | new | Generated with `dotnet ef migrations add AddSprintDateCompleted` (docs/migrations.md); snapshot never hand-edited (NFR-601). |
| `src/Infrastructure/Harmony.Persistence.Migrations.PostgreSql/HarmonyContextMigrations/*_AddSprintDateCompleted.cs` (+ Designer, snapshot) | new | Same, for PostgreSQL. |
| `src/Core/Harmony.Application/DTO/SprintDto.cs` | modify | `DateCompleted` (FR-632); Mapperly maps it by name. |
| `src/Core/Harmony.Application/Features/Boards/Queries/GetSprintsSummary/SprintSummary.cs` | modify | `DateCompleted` (FR-632). |
| `src/Infrastructure/Harmony.Infrastructure/Services/Management/BoardService.cs` | modify | `GetSprintsSummaries` projects `DateCompleted`. |
| `src/Infrastructure/Harmony.Infrastructure/Repositories/CardRepository.cs` | modify | `GetPendingSprintCards` adds `Status == Active` (archived excluded); new `GetSprintIssues`. |
| `src/Core/Harmony.Application/Contracts/Repositories/ICardRepository.cs` | modify | `GetSprintIssues`. |
| `src/Infrastructure/Harmony.Infrastructure/Services/Management/CardService.cs` | modify | `MoveCardsToSprint` / `MoveCardsToBacklog` order by `Position` then `SerialNumber` (FR-603); `GetIssueTypesQuery` only when a moved card is a child card. |
| `src/Infrastructure/Harmony.Infrastructure/Repositories/SprintRepository.cs` | modify | `GetActiveSprints` returns the FR-627 order (sorted in memory after the query: few rows, and ordinal case-insensitive is exact only in .NET). |
| `src/Core/Harmony.Application/Contracts/Repositories/IRetrospectiveRepository.cs`, `src/Infrastructure/Harmony.Infrastructure/Repositories/RetrospectiveRepository.cs` | modify | `GetBySprint`. |
| `src/Core/Harmony.Application/Features/Sprints/SprintLifecycleMessages.cs` | new | Refusal texts. |
| `src/Core/Harmony.Application/Features/Sprints/Commands/StartSprint/StartSprintCommandHandler.cs` | modify | Lock and rules FR-615 to FR-617. |
| `src/Core/Harmony.Application/Features/Boards/Commands/CreateEditSprint/CreateEditSprintCommandHandler.cs` | modify | Edit path under the lock with FR-618 to FR-623 and FR-634; create path unchanged (it is not a lifecycle action and checks nothing stored). |
| `src/Core/Harmony.Application/Features/Sprints/Commands/CompleteSprint/CompleteSprintCommand.cs` | modify | New dates, `ExistingDestinationId()`, declaration. |
| `src/Core/Harmony.Application/Features/Sprints/Commands/CompleteSprint/CompleteSprintCommandHandler.cs` | modify | Rewritten per the handler shape; `IMediator` dependency removed; `IBoardLock`, `ICardService` and `TimeProvider` added. |
| `src/Core/Harmony.Application/Features/Sprints/Commands/DeleteSprint/DeleteSprintCommand.cs`, `DeleteSprintCommandHandler.cs` | new | FR-624 to FR-626. |
| `src/Services/Harmony.Api/Controllers/Management/SprintsController.cs` | modify | `[HttpDelete("{id:guid}")]`. |
| `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` | modify | `api/Sprints/{id:guid} \| DELETE \| resource \| refused \| refused \| - \| access=change; id=sprint` (FR-624, NFR-606). |
| `tests/Harmony.Api.IntegrationTests/Harness/Fixtures.cs` | modify | The fixture sprint gets a start and end date, as every Active sprint has under the new rules. Without dates, `OwningBoardTests.StartSprint_BodyBoardOfOtherBoard_StartsOwnSprint` (Idle, no dates) would now get 409 from FR-616. This is a fixture data change, not a weaker assertion. |
| `tests/Harmony.Api.IntegrationTests/Sprints/SprintLifecycleApiTests.cs` | new | NFR-602 HTTP statuses, FR-624. |
| `tests/Harmony.Application.UnitTests/Features/Sprints/CompleteSprintCommandHandlerCharacterizationTests.cs` | modify | Arrange through `ICardService`, `IBoardLock` and `TimeProvider` substitutes instead of mediator commands; the five `_KnownIssue` tests renamed to the new rule (NFR-607). |
| `tests/Harmony.Application.UnitTests/Features/Sprints/CompleteSprintCommandHandlerTests.cs`, `StartSprintCommandHandlerTests.cs`, `DeleteSprintCommandHandlerTests.cs`, `CreateEditSprintCommandHandlerTests.cs` | new | Handler-level refusal codes and messages (NFR-602). |
| `tests/Harmony.Application.UnitTests/Mapping/ManagementMappingOutputTests.cs` | modify | `DateCompleted` reaches `SprintDto` (FR-632). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/LockWaitProbe.cs` | modify | `IsWaitingOnRowAsync(backendId, table)`; `IsWaitingOnWorkspaceRowAsync` delegates. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/PauseAtFirstWriteInterceptor.cs` | modify | Takes the table names to pause on; the parameterless constructor keeps `UserBoards`/`UserWorkspaces`. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/FailOnWriteInterceptor.cs` | new | Throws on the first `UPDATE` of a named table (FR-613 forced failure). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/SprintLifecycleRequest.cs` | new | One request: own context and connection (`BackendId`), real `StartSprint`, `CreateEditSprint`, `CompleteSprint` and `DeleteSprint` handlers over real repositories, real `CardService` with an `IMediator` that throws if called, and a fixed `TimeProvider`. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/FixedTimeProvider.cs` | new | `TimeProvider` with a set `GetUtcNow()`; no new package. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/TestData.cs` | modify | `SprintAsync` gains optional `start`, `end`; `ListAsync` gains optional category (if it does not take one already). |
| `tests/Harmony.Infrastructure.IntegrationTests/Sprints/*.cs` | new | `BoardLockTests`, `CompleteSprintTests`, `DeleteSprintTests`, `SprintLifecycleRaceTests`. |
| `tests/Harmony.Infrastructure.IntegrationTests/Services/CardServiceMoveTests.cs` | new | Pins the Backlog and Sprint views' moves before and after the CardService change (Flagged concern 4). |
| `tests/Harmony.Infrastructure.IntegrationTests/Repositories/CardRepositoryTests.cs`, `SprintRepositoryTests.cs` (new) | modify / new | Pending-issue definition; FR-627 order. |
| `tests/Harmony.Infrastructure.IntegrationTests/Migrations/SprintDateCompletedMigrationTests.cs` | new | NFR-601. |
| `src/Web/Harmony.Client.Infrastructure/Models/Board/SprintLifecycleRules.cs` | new | Pure client rules (action visibility, Complete button, default dates, read-only dates) so they are unit-testable. |
| `src/Web/Harmony.Client.Infrastructure/Managers/Project/ISprintManager.cs`, `SprintManager.cs` | modify | `DeleteSprint(Guid)` on `SprintEndpoints.Sprint(id)`. |
| `src/Web/Harmony.Client/Pages/Management/Sprints.razor(.cs)`, `Sprint.razor(.cs)` | modify | Delete for Idle (error colour, confirmation with count); show the Api's message; reload after any result. |
| `src/Web/Harmony.Client/Shared/Modals/CompleteSprintModal.razor(.cs)` | modify | Date pickers for "new sprint", Complete button rule, sends the dates, snackbar restored (it is commented out today). New parameters `SprintStartDate`, `SprintEndDate`. |
| `src/Web/Harmony.Client/Shared/Modals/CreateEditSprintModal.razor(.cs)` | modify | `Status` parameter; read-only dates with helper text (FR-630). |
| `tests/Harmony.Client.Infrastructure.UnitTests/Models/SprintLifecycleRulesTests.cs`, `Managers/SprintManagerTests.cs` | new | FR-628, FR-629, FR-630, FR-635. |
| `docs/roadmap.md` | modify | Drop the R-17 known-issue line (line 556); add a "From #56" block under "Later" for Flagged concern 1. |
| `docs/adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md` | modify | One follow-up bullet: card-level writes do not take the board lock (spec Flagged concern 1). |
| `CHANGELOG.md` | modify | `[Unreleased]`: the rules, delete, and "new sprint now needs dates" (Flagged concern 2). |
| `c:\repos\harmony-docs\guide\scrum\sprints.md` | modify | Separate PR in harmony-docs (spec Communication), linked from this PR. |

Shared hot spots: `ServiceCollectionExtensions.cs` (one line), both migration snapshots, `authorization-matrix.md`, `Fixtures.cs`, `docs/roadmap.md`. No `Directory.Packages.props` change and no new NuGet package. `docs/architecture/overview.md` has no R-17 entry (checked 2026-12-28), so it does not change.

## Tasks

Tasks run in order. `[P]` marks a task that touches no file used by another `[P]` task. Each task starts with a failing test. Integration test methods are `[BothProviders]`, one case per method (`HarnessConventionTests`).

- [x] **T1** Board lock and harness generalisation - covers NFR-603, FR-614 (probe) - files: `IBoardLock.cs`, `ILockedTransaction.cs`, `IWorkspaceLock.cs`, `OwningRowLock.cs`, `WorkspaceLock.cs`, `BoardLock.cs`, `ServiceCollectionExtensions.cs`, `Harness/LockWaitProbe.cs`, `Harness/PauseAtFirstWriteInterceptor.cs`, `Sprints/BoardLockTests.cs`. Proof (red: does not compile):
  - `BoardLockTests.BoardLock_HeldByOther_SecondBeginWaitsOnBoardRow` [NFR-603, FR-614]
  - `BoardLockTests.BoardLock_UnknownBoard_ThrowsAndLeavesNoTransaction` [NFR-603]
  - `BoardLockTests.BoardLock_Held_SprintInsertOnSameBoardDoesNotWait` [NFR-603] (FK checks of inserts into `Sprints` and `Cards` must not wait).
  - The whole `MemberChanges` namespace stays green (refactor guard).
- [x] **T2** `DateCompleted` column, migrations, DTOs - covers NFR-601, FR-632 - files: `Sprint.cs`, `SprintConfiguration.cs`, both migrations and snapshots, `SprintDto.cs`, `SprintSummary.cs`, `BoardService.cs`, `Migrations/SprintDateCompletedMigrationTests.cs`, `ManagementMappingOutputTests.cs`, `Services/BoardServiceLoadBoardTests.cs`. Proof:
  - `SprintDateCompletedMigrationTests.Migrate_ExistingSprints_KeepValuesAndHaveNoCompletionTime` [NFR-601]: migrate to the migration before, insert a user, workspace, board, one Completed sprint with dates and one Idle sprint with plain SQL, migrate to the end, and check that every value is kept and `DateCompleted` is null.
  - The existing `MigrationTests` (applied in order, no pending model changes) stay green.
  - `ManagementMappingOutputTests.ToSprintDto_CompletedSprint_CopiesDateCompleted` [FR-632]
  - `BoardServiceLoadBoardTests.GetSprintsSummaries_CompletedSprint_ReturnsDateCompleted` [FR-632]
- [x] **T3** Characterise and adjust the shared card moves and the pending-issue query - covers FR-603, FR-604, FR-610, FR-635, Flagged concern 4 - files: `CardService.cs`, `CardRepository.cs`, `ICardRepository.cs`, `Services/CardServiceMoveTests.cs`, `Repositories/CardRepositoryTests.cs`. First write the pins against today's code (they pass), then the red ones:
  - pin: `CardServiceMoveTests.MoveCardsToSprint_ChildCard_DetachesAndTakesFirstIssueType` [FR-604] (the Backlog view path that needs `GetIssueTypesQuery`)
  - pin: `CardServiceMoveTests.MoveCardsToSprint_AppendsAfterListMaximum_StatusActive` [FR-604]
  - red: `CardServiceMoveTests.MoveCardsToBacklog_EqualPositions_OrdersBySerialNumber` [FR-603]
  - red: `CardServiceMoveTests.MoveCardsToSprint_TopLevelCardsOnly_DispatchesNoQuery` [NFR-603] (throwing mediator)
  - red: `CardRepositoryTests.GetPendingSprintCards_ArchivedAndDoneIssues_AreExcluded` [FR-610, FR-635]
  - `GetSprintIssues` is added here and proven in T7.
- [x] **T4** Start rules - covers FR-615, FR-616, FR-617 - files: `SprintLifecycleMessages.cs`, `StartSprintCommandHandler.cs`, `StartSprintCommandHandlerTests.cs`, `Harness/Fixtures.cs` (Api). Proof:
  - `Handle_ActiveSprint_RefusesWithConflict`, `Handle_CompletedSprint_RefusesWithConflict` [FR-615]
  - `Handle_IdleSprintWithoutEndDate_RefusesWithConflict`, `Handle_IdleSprintWithoutStartDate_RefusesWithConflict` [FR-616]
  - `Handle_IdleSprintWithDates_StartsAndCommits`, `Handle_BoardHasAnotherActiveSprint_StillStarts` [FR-617]
  - `Handle_SprintGoneUnderLock_RefusesWithConflict` [FR-614]
  - Each refusal asserts `ResultCode.Conflict`, the message, no `Update` and no `CommitAsync` (NFR-602).
- [x] **T5** Edit rules - covers FR-618 to FR-623, FR-634 - files: `CreateEditSprintCommandHandler.cs`, `CreateEditSprintCommandHandlerTests.cs`. "Same calendar date" is `a?.Date == b?.Date`. For an Active sprint with a stored start date, the stored value is kept. Proof:
  - `Handle_CompletedSprintNewEndDate_RefusesWithConflict` [FR-618]
  - `Handle_CompletedSprintSameDatesNewName_StoresName`, `Handle_CompletedSprintWithoutDates_RenamesWithEmptyDates` [FR-619]
  - `Handle_ActiveSprintNewStartDate_RefusesWithConflict` [FR-620]
  - `Handle_ActiveSprintWithoutStart_StoresGivenDates` [FR-621]
  - `Handle_ActiveSprintEmptiedEndDate_RefusesWithConflict`, `Handle_LegacyActiveSprintWithoutDates_RenamesWithEmptyDates` [FR-622]
  - `Handle_ActiveSprintLaterEndDate_Stores`, `Handle_ActiveSprintEndBeforeStart_InputRefusal`, `Handle_ActiveSprintEndEqualsStart_Stores` [FR-623]
  - `Handle_IdleSprintClearsDates_Stores`, `Handle_IdleSprintStartAfterEnd_InputRefusal` [FR-634]
- [x] **T6** Completion - covers FR-601 to FR-613, FR-633, NFR-603, NFR-605, NFR-607 - files: `CompleteSprintCommand.cs`, `CompleteSprintCommandHandler.cs`, `CompleteSprintCommandHandlerCharacterizationTests.cs`, `CompleteSprintCommandHandlerTests.cs`, `Harness/SprintLifecycleRequest.cs`, `Harness/FailOnWriteInterceptor.cs`, `Harness/FixedTimeProvider.cs`, `Harness/TestData.cs`, `Sprints/CompleteSprintTests.cs`. Proof:
  - NFR-607 renames in the characterization class (each keeps `Bug=57` and gains its `Requirement`):
    - `Handle_IdleSprint_CompletesIt_KnownIssue` → `Handle_IdleSprint_RefusesWithConflict` [FR-601]
    - `Handle_NoOptionChosen_..._KnownIssue` → `Handle_NoDestinationWithUnfinishedIssues_RefusesWithConflict` [FR-602]
    - `Handle_CreateNewSprintFails_ThrowsNullReferenceException_KnownIssue` → `Handle_CreateNewSprintFails_FailsWithItsMessageAndCommitsNothing` [FR-613]
    - `Handle_CreateNewSprint_CreatesItWithoutDates_KnownIssue` → `Handle_CreateNewSprint_CreatesItWithTheRequestDates` [FR-606, FR-607]
    - `Handle_MoveToSprint_TakesTheFirstOpenListInLoadOrder_KnownIssue` → `Handle_MoveToSprint_TakesTheTodoOrInProgressListWithLowestPosition` [FR-609]
  - The other characterization tests keep their names and assertions; only their arrangement changes from mediator to `ICardService`. `Handle_MoveToSprintWithoutOpenList_...` also asserts `Conflict` [FR-608]. `Handle_MoveFails_...` and `Handle_SprintUpdateWritesNothing_Fails` also assert no `CommitAsync` [FR-613].
  - `CompleteSprintCommandHandlerTests` (unit):
    - `Handle_CompletedSprint_RefusesWithConflict` [FR-601]
    - `Handle_DestinationIsItself_…`, `Handle_DestinationCompleted_…`, `Handle_DestinationGoneUnderLock_RefusesWithConflict` [FR-605]
    - `Handle_NewSprintWithoutEndDate_InputRefusal`, `Handle_NewSprintStartAfterEnd_InputRefusal`, `Handle_NewSprintEqualDates_Accepted` [FR-606]
    - `Handle_TwoDestinations_InputRefusal`, `Declare_MoveToSprintIdEmpty_DeclaresNoDestination` [FR-633]
    - `Handle_NoUnfinishedIssuesNoDestination_CompletesWithoutMoving` [FR-611]
    - `Handle_Completes_StoresCompletedAndUtcTime` [FR-612]
    - Each refusal asserts code, message, no writes and no commit [NFR-602].
  - `CompleteSprintTests` (integration, real data):
    - `Complete_ToBacklog_AppendsByPositionThenSerial` [FR-603]
    - `Complete_ToExistingSprint_PutsIssuesInLowestTodoOrInProgressList` [FR-604, FR-609]
    - `Complete_ToNewSprint_CreatesNamedIdleSprintWithDates` [FR-607]
    - `Complete_ArchivedAndDoneIssues_StayInCompletedSprint` [FR-610]
    - `Complete_NoUnfinishedToNewSprint_CreatesEmptySprintWithoutTodoList` [FR-611]
    - `Complete_StoresDateCompletedFromClock` [FR-612]
    - `Complete_FailsAfterMoves_StoresNothing` [FR-613]: `FailOnWriteInterceptor` on the `UPDATE` of `Sprints`, which runs after the new sprint's insert and the card moves.
    - `Complete_ToExistingSprint_CallsNoMediator` [NFR-603]
    - `Complete_500UnfinishedIssues_StoresWithinBound` [NFR-605]: a stopwatch around the handler with no competing request, so it is an upper bound of lock to commit. It fails above 10 s and writes the time with `TestContext.Current.SendDiagnosticMessage`.
- [x] **T7** Delete - covers FR-624, FR-625, FR-626, NFR-606 - files: `DeleteSprintCommand.cs`, `DeleteSprintCommandHandler.cs`, `ICardRepository.cs`/`CardRepository.cs` (`GetSprintIssues`), `IRetrospectiveRepository.cs`/`RetrospectiveRepository.cs`, `SprintsController.cs`, `authorization-matrix.md`, `DeleteSprintCommandHandlerTests.cs`, `Sprints/DeleteSprintTests.cs`, `Harness/SprintLifecycleRequest.cs`. Order under the lock: non-archived issues go through `MoveCardsToBacklog`; archived issues get `SprintId = null` (`UpdateRange`); the retrospective gets `SprintId = null`; then `ISprintRepository.Delete`. Proof:
  - `Handle_ActiveSprint_RefusesWithConflict`, `Handle_CompletedSprint_RefusesWithConflict` [FR-625]
  - `DeleteSprintTests.Delete_IdleSprintWithIssuesAndRetrospective_MovesUnlinksAndDeletes` [FR-626]
  - The Api matrix tests (FR-020, FR-030, FR-220, FR-223, FR-230) fail until the matrix line exists [FR-624, NFR-606].
- [x] **T8** Concurrency - covers FR-614, NFR-604 - files: `Sprints/SprintLifecycleRaceTests.cs`, `Harness/SprintLifecycleRequest.cs`. Each test pauses the first request at its first write with `PauseAtFirstWriteInterceptor("Sprints", "Cards")`. It starts the second request, waits for `IsWaitingOnRowAsync(backend, "Boards")` (bounded, as in #35), then releases the first. To keep red-first, the tests are **written at the start of T6 and T7**, and this task only runs them 10 times for stability:
  - `TwoCompletions_SameSprint_SecondIsRefused` [FR-614]: written first in T6. Red against today's handler, where both requests succeed and the probe never sees a wait.
  - `Complete_LockWaitTimesOut_FailsAndStoresNothing` [NFR-604]: command timeout 2 s, as in `WorkspaceLockTests`. Written in T6, red for the same reason.
  - `DeleteThenCompleteToIt_CompletionIsRefused` and `CompleteToItThenDelete_DeleteMovesArrivedIssuesToBacklog` [FR-614]: written first in T7. Red because the delete command does not exist yet.
  - The red runs go in the plan's Verification section, as #35 did.
- [x] **T9** [P] Board order of Active sprints - covers FR-627 - files: `SprintRepository.cs`, `Repositories/SprintRepositoryTests.cs`. Proof:
  - `GetActiveSprints_MixedStartDates_EarliestFirstEmptyLast` [FR-627]
  - `GetActiveSprints_SameStartDate_OrdersByNameIgnoringCase` [FR-627]
  - `GetBoardHandler` keeps `activeSprints[0]`, which is now the FR-627 choice.
- [x] **T10** Api statuses - covers NFR-602, FR-624 - files: `tests/Harmony.Api.IntegrationTests/Sprints/SprintLifecycleApiTests.cs`. Proof:
  - `Start_ActiveSprint_Returns409` [NFR-602, FR-615]
  - `Complete_IdleSprint_Returns409` [NFR-602, FR-601]
  - `Edit_CompletedSprintDates_Returns409` [NFR-602, FR-618] (`POST api/Board/{id}/sprints` with `SprintId`)
  - `Delete_ActiveSprint_Returns409` [NFR-602, FR-625]
  - `Complete_TwoDestinations_Returns200NotSucceeded` [NFR-602, FR-633]
  - `Delete_IdleSprint_Returns200AndDeletes` [FR-624]
- [x] **T11** [P] Client - covers FR-628 to FR-631, FR-635 - files: `SprintLifecycleRules.cs`, `ISprintManager.cs`, `SprintManager.cs`, `Sprints.razor(.cs)`, `Sprint.razor(.cs)`, `CompleteSprintModal.razor(.cs)`, `CreateEditSprintModal.razor(.cs)`, `SprintLifecycleRulesTests.cs`, `SprintManagerTests.cs`. The delete confirmation's count is the `TotalCount` of `GetSprintCards` with `Status = Active`, `pageSize = 1` (no contract change). Proof:
  - `SprintLifecycleRulesTests.Actions_PerStatus_StartIdleCompleteActiveDeleteIdle` [FR-628]
  - `DefaultNewSprintDates_SprintWithDates_TodayPlusLength`, `DefaultNewSprintDates_MissingDate_TodayPlus14` [FR-629]
  - `CanComplete_NewSprintStartAfterEnd_False` [FR-629]
  - `DateFields_Completed_BothReadOnly`, `DateFields_ActiveWithStart_StartReadOnly` [FR-630]
  - `CanComplete_UnfinishedNoDestination_False`, `CanComplete_NoUnfinished_TrueWithoutDestination` [FR-635]
  - `SprintManagerTests.DeleteSprint_Refused409_ReturnsApiMessage` [FR-628]
  - FR-631 and the visual parts: manual run (Proof).
- [x] **T12** Documentation - covers the spec's Rollout and Communication sections - files: `docs/roadmap.md`, the ADR follow-up, `CHANGELOG.md`, harmony-docs `guide/scrum/sprints.md` (its own branch and PR in that repository). Proof: review; the harmony-docs PR link goes in this PR's body.

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-601 | T6, T10 | `Handle_IdleSprint_RefusesWithConflict`, `Handle_CompletedSprint_RefusesWithConflict`, `Complete_IdleSprint_Returns409` |
| FR-602 | T6 | `Handle_NoDestinationWithUnfinishedIssues_RefusesWithConflict` |
| FR-603 | T3, T6 | `MoveCardsToBacklog_EqualPositions_OrdersBySerialNumber`, `Complete_ToBacklog_AppendsByPositionThenSerial` |
| FR-604 | T3, T6 | `MoveCardsToSprint_AppendsAfterListMaximum_StatusActive`, `MoveCardsToSprint_ChildCard_DetachesAndTakesFirstIssueType`, `Complete_ToExistingSprint_PutsIssuesInLowestTodoOrInProgressList` |
| FR-605 | T6 | `Handle_DestinationIsItself_…`, `Handle_DestinationCompleted_…`, `Handle_DestinationGoneUnderLock_RefusesWithConflict` |
| FR-606 | T6 | `Handle_NewSprintWithoutEndDate_InputRefusal`, `Handle_NewSprintStartAfterEnd_InputRefusal`, `Handle_NewSprintEqualDates_Accepted`, `Handle_CreateNewSprint_CreatesItWithTheRequestDates` |
| FR-607 | T6 | `Handle_CreateNewSprint_CreatesItWithTheRequestDates`, `Complete_ToNewSprint_CreatesNamedIdleSprintWithDates` |
| FR-608 | T6 | `Handle_MoveToSprintWithoutOpenList_FailsAndLeavesTheSprintActive` (now asserts `Conflict`) |
| FR-609 | T6 | `Handle_MoveToSprint_TakesTheTodoOrInProgressListWithLowestPosition`, `Complete_ToExistingSprint_PutsIssuesInLowestTodoOrInProgressList` |
| FR-610 | T3, T6 | `GetPendingSprintCards_ArchivedAndDoneIssues_AreExcluded`, `Complete_ArchivedAndDoneIssues_StayInCompletedSprint` |
| FR-611 | T6 | `Handle_NoUnfinishedIssuesNoDestination_CompletesWithoutMoving`, `Complete_NoUnfinishedToNewSprint_CreatesEmptySprintWithoutTodoList` |
| FR-612 | T6 | `Handle_Completes_StoresCompletedAndUtcTime`, `Complete_StoresDateCompletedFromClock` |
| FR-613 | T6 | `Handle_CreateNewSprintFails_FailsWithItsMessageAndCommitsNothing`, `Complete_FailsAfterMoves_StoresNothing` |
| FR-614 | T1, T4, T8 | `BoardLock_HeldByOther_SecondBeginWaitsOnBoardRow`, `Handle_SprintGoneUnderLock_RefusesWithConflict`, the three `SprintLifecycleRaceTests` races |
| FR-615 | T4, T10 | `Handle_ActiveSprint_…`, `Handle_CompletedSprint_…`, `Start_ActiveSprint_Returns409` |
| FR-616 | T4 | `Handle_IdleSprintWithoutEndDate_…`, `Handle_IdleSprintWithoutStartDate_…` |
| FR-617 | T4 | `Handle_IdleSprintWithDates_StartsAndCommits`, `Handle_BoardHasAnotherActiveSprint_StillStarts` |
| FR-618 | T5, T10 | `Handle_CompletedSprintNewEndDate_RefusesWithConflict`, `Edit_CompletedSprintDates_Returns409` |
| FR-619 | T5 | `Handle_CompletedSprintSameDatesNewName_StoresName`, `Handle_CompletedSprintWithoutDates_RenamesWithEmptyDates`, Api `Edit_CompletedSprintWithoutDates_RenamesWithEmptyDates` |
| FR-620 | T5 | `Handle_ActiveSprintNewStartDate_RefusesWithConflict` |
| FR-621 | T5 | `Handle_ActiveSprintWithoutStart_StoresGivenDates` |
| FR-622 | T5 | `Handle_ActiveSprintEmptiedEndDate_RefusesWithConflict`, `Handle_LegacyActiveSprintWithoutDates_RenamesWithEmptyDates`, Api `Edit_ActiveSprintEmptiedEndDate_Returns409` |
| FR-623 | T5 | `Handle_ActiveSprintLaterEndDate_Stores`, `Handle_ActiveSprintEndBeforeStart_InputRefusal`, `Handle_ActiveSprintEndEqualsStart_Stores` |
| FR-624 | T7, T10 | Api matrix tests with the new line; `Delete_IdleSprint_Returns200AndDeletes` |
| FR-625 | T7, T10 | `DeleteSprintCommandHandlerTests` refusals; `Delete_ActiveSprint_Returns409` |
| FR-626 | T7 | `Delete_IdleSprintWithIssuesAndRetrospective_MovesUnlinksAndDeletes` |
| FR-627 | T9 | `GetActiveSprints_MixedStartDates_EarliestFirstEmptyLast`, `GetActiveSprints_SameStartDate_OrdersByNameIgnoringCase` |
| FR-628 | T11 | `Actions_PerStatus_StartIdleCompleteActiveDeleteIdle`, `DeleteSprint_Refused409_ReturnsApiMessage`; manual run |
| FR-629 | T11 | `DefaultNewSprintDates_*`, `CanComplete_NewSprintStartAfterEnd_False`; manual run |
| FR-630 | T11 | `DateFields_*`; manual run |
| FR-631 | T11 | `DeleteConfirmation_StatesHowManyIssuesMove` (text), Api `GetCards_OnePerPage_TotalCountIsAllMatchingIssues` (count source), manual run |
| FR-632 | T2 | `ToSprintDto_CompletedSprint_CopiesDateCompleted`, `GetSprintsSummaries_CompletedSprint_ReturnsDateCompleted` |
| FR-633 | T6, T10 | `Handle_TwoDestinations_InputRefusal`, `Declare_MoveToSprintIdEmpty_DeclaresNoDestination`, `Complete_TwoDestinations_Returns200NotSucceeded` |
| FR-634 | T5 | `Handle_IdleSprintClearsDates_Stores`, `Handle_IdleSprintStartAfterEnd_InputRefusal`, Api `EditIdleSprint_ClearsBothDates_WhileCreateStillRequiresThem` |
| FR-635 | T3, T11 | `GetPendingSprintCards_ArchivedAndDoneIssues_AreExcluded`, `CanComplete_*` |
| NFR-601 | T2 | `Migrate_ExistingSprints_KeepValuesAndHaveNoCompletionTime`, `MigrationTests` |
| NFR-602 | T4-T7, T10 | Every handler refusal test (code and message); the six `SprintLifecycleApiTests` |
| NFR-603 | T1, T3, T6 | `BoardLockTests` (3), `MoveCardsToSprint_TopLevelCardsOnly_DispatchesNoQuery`, `Complete_ToExistingSprint_CallsNoMediator` |
| NFR-604 | T8 | `Complete_LockWaitTimesOut_FailsAndStoresNothing` |
| NFR-605 | T6 | `Complete_500UnfinishedIssues_StoresWithinBound` |
| NFR-606 | T7 | Matrix line plus the anonymous, non-member and Observer rules; `Discovery_TestHost_FindsOneEndpointPerControllerAction`, `MatrixFile_Counts_PerRequiredAccess` |
| NFR-607 | T6 | The five renamed tests; roadmap line removed in T12 |
| NFR-608 | verify | `Handle_Refusal_ReturnsLocalizedMessage` in the start, complete, edit and delete handler tests |

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **Riskiest: completion rewrite.** It changes the code path the Backlog and Sprint views share (`CardService` moves). | Medium / high | T3 pins today's behaviour of both moves, including the child-card issue-type path, *before* the change. The only behaviour changes are the serial-number tie-break and the lazy issue-type query. |
| Nested transaction: anything inside a lifecycle handler that opens its own lock or transaction (for example a mediator-dispatched command) throws "connection already in a transaction". | Low after the rewrite / 500 | Handlers no longer use `IMediator`. `Complete_ToExistingSprint_CallsNoMediator` uses a throwing mediator. |
| The `OwningRowLock` refactor changes the workspace lock. | Low / high (#35 regressions) | The SQL and messages are moved, not rewritten. The `MemberChanges` suite (32 tests, both providers) runs in T1. |
| The FR-613 interceptor fires on the wrong statement (EF batches `UPDATE Cards` and `UPDATE Sprints` into one command). | Medium / test gives a false result | The completed sprint's `Update` is its own `SaveChangesAsync` call after the moves, so it is a separate command. The test also asserts that the new sprint row and the moved cards existed inside the transaction before the throw (read through the same context). |
| The pause interceptor misses the first write in the race tests. | Medium / test times out | Match `UPDATE`, `INSERT` or `DELETE` plus the table name, case-insensitive, as #35 does. `BoundedWait` names what it waited for. |
| Card-level writes (archive, move into or out of a sprint) do not take the board lock (spec Flagged concern 1). | Low / one 500 or one stale move | Accepted as recommended in the spec. Recorded in the ADR's follow-up and in the roadmap's "From #56" block (T12). |
| Old clients or integrators that send "new sprint" without dates get an input refusal (Flagged concern 2). | Low | `CHANGELOG.md` and the harmony-docs page say so. |
| The Api fixture's sprint now has dates. | Low | Snapshots compare before and after, so values do not matter. `OwningBoardTests` and all matrix rows keep their assertions. A 409 counts as "let in" for allowed rows and is not owner-inconclusive (`RowVerdict.cs:82`). |
| PostgreSQL `timestamp without time zone` receives a `DateTime` with `Kind=Utc`. | Low / runtime error | The Api runs with Npgsql's legacy timestamp behaviour (spec). `Complete_StoresDateCompletedFromClock` runs on PostgreSQL. |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Keep dispatching the move and create commands through the mediator inside the lock | `CreateEditSprintCommand`'s edit path now takes the board lock itself (nested transaction), the authorization step would run again for each command, and `GetIssueTypesQuery` reads the cache inside the lock (ADR rule 4). |
| A generic `IRowLock.BeginAsync<TEntity>(id)` contract instead of `IBoardLock` | The spec asks for a board lock "next to `IWorkspaceLock`, same shape". A generic contract lets handlers lock any table, and the Application layer has no entity-to-owning-row rule. The sharing sits in Infrastructure (`OwningRowLock`) instead. |
| Put the transition rules on the `Sprint` entity (`Start()`, `Complete()`) | The domain is anemic everywhere else, and ADR 2026-11-30 rule 5 keeps rules in handlers. |
| Sort Active sprints in SQL | `ORDER BY UPPER(Name)` follows each database's collation, so it is not ordinal on PostgreSQL. A board has a handful of Active sprints, so sorting in memory is exact and cheap. |
| A new count field on `SprintSummary` for the delete confirmation | It changes the contract for one dialog. `GetSprintCards` with `Status = Active` already gives the count. |
| bUnit tests for the Razor dialogs | Not a package in the repository (it would need approval). The rules move into `SprintLifecycleRules`, which plain xUnit tests cover; the visual parts are checked by a manual run. |

## Migration and rollback

- **Migration:** `AddSprintDateCompleted` in both migrations projects, generated with `dotnet ef migrations add` (docs/migrations.md); the snapshot is never hand-edited. It adds one nullable column, `Sprints.DateCompleted` (`datetime2` / `timestamp without time zone`), with no default and no backfill. It is additive, takes only a brief schema lock on `Sprints`, and runs at startup through `Database.Migrate()`. Existing Completed sprints keep a null completion time (spec Open questions: no backfill).
- **Rollback:** redeploy the previous release. The old code ignores the extra nullable column, so no down-migration is needed. Sprints deleted under the new code stay deleted; their issues are in the backlog and their retrospectives remain. If the column must go, run `dotnet ef database update <previous migration>` per provider, which drops only `DateCompleted`.
- **No feature flag** (spec Rollout).

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` - ends with `0 Error(s)`; code warnings not above `WARNING_BASELINE` in `.github/workflows/ci.yml`; no new NU19xx.
- Test: `dotnet test --solution Harmony.slnx` - all green.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` - all green on SQL Server and PostgreSQL. Data layer, migrations and lock changed.
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` - all green, including the matrix with the new DELETE line.
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit 0.
- Traceability: `dotnet test --solution Harmony.slnx --filter-trait "Requirement=FR-6xx" --ignore-exit-code 8` and the integration and Api runs with the same filter, for every ID FR-601 to FR-635 and NFR-601 to NFR-607 except FR-631 (manual), each with `total` above 0. `grep -r "_KnownIssue" tests/Harmony.Application.UnitTests/Features/Sprints` returns nothing.
- Regression: the `MemberChanges` namespace and `OwningBoardTests` green, unchanged except `Harness/LockWaitProbe.cs`, `Harness/PauseAtFirstWriteInterceptor.cs` and `Harness/Fixtures.cs`.
- Stability: `1..10 | % { dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true --filter-trait "Requirement=FR-614"; if ($LASTEXITCODE) { throw "run $_ failed" } }` - 10 green runs.
- Manual run (`dotnet run --project src/Aspire/Harmony.AppHost`, client at https://localhost:7096), on a Scrum board:
  - Sprints view: Start only on Idle, Complete only on Active, Delete only on Idle (FR-628).
  - Complete with "new sprint": the dates are pre-filled and the button is disabled while they are invalid (FR-629, FR-635).
  - The edit dialog's dates are read-only for Completed sprints, and the start date for Active sprints (FR-630).
  - The delete confirmation shows the issue count (FR-631).
  - A stale Complete shows the 409 message and reloads.
  - Screenshots attached to the PR.

## Verification

Red runs of the race tests (T8), written before the code they prove:

- 2026-12-28, T6, against the pre-#56 `CompleteSprintCommandHandler` (no board lock), both providers: `TwoCompletions_SameSprint_SecondIsRefused` failed at `outcome.SecondWaited` (the second completion never waited on the board row); `Complete_LockWaitTimesOut_FailsAndStoresNothing` failed because the completion did not throw (it never waited, so it could not time out). Green after the T6 rewrite.
- 2026-12-28, T7, before `DeleteSprintCommand` existed: `DeleteThenCompleteToIt_CompletionIsRefused`, `CompleteToItThenDelete_DeleteMovesArrivedIssuesToBacklog`, `DeleteSprintTests` and `DeleteSprintCommandHandlerTests` did not compile (CS0234, namespace `DeleteSprint` missing). With the endpoint but without its matrix line, `MatrixCheckTests.TestHostAndMatrixFile_AreConsistent` failed: "The endpoint DELETE api/Sprints/{id:guid} ... has no line in the matrix file".

Stability (T8), 2026-12-28 on Docker Desktop: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true --filter-trait "Requirement=FR-614"` ran 10 times in a row; every run passed 8 of 8 (the four races and the lock tests, on both providers), with no failure or retry.

Api statuses (T10), 2026-12-28: the six `SprintLifecycleApiTests` passed on their first run, because the handlers' result codes came with T4 to T7 and `AccessRefusalFilter` already maps `Conflict` to 409. To show they are not vacuous, the `Conflict => 409` line of `AccessRefusalFilter.StatusFor` was removed for one run: the four 409 tests failed and the two 200 tests passed. The line was restored with `git checkout` before the commit.

Client (T11), 2026-12-28: `SprintLifecycleRulesTests` and `SprintManagerTests` were red first (CS0103/CS0246: `SprintLifecycleRules`, `CompletionDestination` and `ISprintManager.DeleteSprint` missing; then CS0117 for `DeleteConfirmation`), then green. `Harmony.Client` builds with the same 382 warnings as before the change. The manual run of the Sprints view, Sprint view and both dialogs (FR-628 to FR-631, FR-635) has not been done yet; it belongs to `/sdlc-verify`.

NFR-605 (`Complete_500UnfinishedIssues_StoresWithinBound`, run with `-diagnostics`), 2026-12-28 on Docker Desktop: SQL Server 1116 ms, PostgreSQL 305 ms (bound 10 s, target 5 s).

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-12-28 | T2 | `Sprint.cs` also lost a double space in `Goal {  get; set; }`: the file changed, so it has to pass `dotnet format`. `SprintDateCompletedMigrationTests` seeds the user, workspace and board through `TestBoard` (EF) after migrating to the previous migration, because only `Sprints` changes; the sprints are inserted with plain SQL as planned. |
| 2026-12-28 | T3 | `ICardRepository.cs` and `CardRepository.cs` were tab-indented, so `dotnet format whitespace` was applied to both: they changed, so they have to pass `dotnet format`. Whitespace only; `git diff -w` shows the planned changes alone. `TestData.ListAsync` gained its optional category here (planned for T6) because the T3 tests need TODO and DONE lists. |
| 2026-12-28 | T6 | `Complete_FailsAfterMoves_StoresNothing` expects `DbUpdateException` (EF wraps the interceptor's exception) with the forced `InvalidOperationException` inside, not the bare exception. The tracked new sprint and moved issue are still asserted before the rollback check, as planned. The handler keeps the existing message key "Login required to complete this operator". `SprintLifecycleRequest` exposes `CompleteAsync` only; `StartAsync` and the edit and delete handlers are added when a test needs them (T7). |
| 2026-12-28 | T7 | Four existing pins had to change for the new endpoint and command; the owner approved updating them (2026-12-28). `request-types-develop.txt` (#46) gains `DeleteSprintCommand` and `RequestInventoryTests` its count (95 to 96). `MatrixFile_Counts_PerRequiredAccess` resource 80 to 81 and change 43 to 44. `Discovery_TestHost_FindsOneEndpointPerControllerAction` 105 to 106. `RoleRows_PerRuleCountsMatchSpec` Observer, Public reader and Workspace insider 69 to 70, Board Member 46 to 47, total 264 to 268. Each now also carries `FR-624`. The success text is "Sprint has been deleted" (spec API contract), not "Sprint deleted". A destination deleted while a completion waited is refused with the FR-605 text, so `DeleteThenCompleteToIt_CompletionIsRefused` asserts `ChooseOpenDestination`. `DeleteSprintCommandHandlerTests` also has `Handle_SprintGoneUnderLock_RefusesWithConflict` [FR-614]. `TestData.RetrospectiveAsync` was added for FR-626. In `IRetrospectiveRepository` `GetBySprint` returns `Task<Retrospective>` (no `?`): Application has nullable disabled, and `?` would add a CS8632 warning. The matrix line goes before the GET line, because verbs sort alphabetically. |
| 2026-12-28 | T9 | `TestData.SprintAsync` gained an optional `name`, because both tests name their sprints (the spec's Alpha, Beta, Legacy example). `GetActiveSprints_SameStartDate_OrdersByNameIgnoringCase` also covers the last key: "Alpha" and "ALPHA" fall back to the Id. |
| 2026-12-28 | T11 | FR-631's text is a pure rule too (`SprintLifecycleRules.DeleteConfirmation`, test `DeleteConfirmation_StatesHowManyIssuesMove`), so it has a unit test as well as the manual check. It follows the spec's wording with the count spelled for one issue ("Its 1 issue") and none ("It has no issues to move to the backlog."). The `Confirmation` dialog renders its text as markup, so the pages HTML-encode it (the sprint name is user input). More rule tests than listed: `CanComplete_NewSprintDateMissing_False`, `CanComplete_NewSprintBothDatesInOrder_True`, `CanComplete_UnfinishedOneDestination_True`, `DateFields_ActiveWithoutStartOrIdle_Editable`. `CompleteSprintModal` had its snackbar call commented out, so a refusal showed nothing; it now shows the Api's message and closes on a 409 (stale page) so the page reloads, and stays open on an input refusal. After a delete the Sprint page goes back to the Sprints list. `SprintManager.cs`, `Sprint.razor.cs` and `CompleteSprintModal.razor.cs` got `dotnet format whitespace` for pre-existing whitespace (one line each). |
| 2026-12-28 | T12 | `CHANGELOG.md` had no `[Unreleased]` section; it is added above 3.1.0. R-17's row in `docs/roadmap.md` is set to done in this pull request, as #57 did for R-05. The harmony-docs change is committed on its own `feature/56-sprint-lifecycle-rules` branch in that repository; pushing it and opening its pull request wait for the owner, and its link goes in this pull request's body. |
| 2026-12-28 | verify | The Coverage table had no row for NFR-608 and no test carried NFR-606. Four tests were added, `Handle_Refusal_ReturnsLocalizedMessage` in each lifecycle handler's test class [NFR-608]: the localizer returns a translation, and the refusal must carry it. Each class now keeps its localizer substitute in a field. Replacing `_localizer[...]` with the raw key in `StartSprintCommandHandler` failed its test; the line was restored. `Discovery_TestHost_FindsOneEndpointPerControllerAction` and `MatrixFile_Counts_PerRequiredAccess` already prove the delete endpoint's matrix line and its `access=change`; they now also carry `NFR-606`. |
| 2026-12-28 | review | The self-review found two defects that no test reached. (1) `CreateEditSprintCommand` kept `[Required]` on `StartDate` and `EndDate`, so MVC answered 400 before the handler ran, and the client could not save, for every empty-date edit (FR-619, FR-622, FR-634). It also broke NFR-602, because a refusal must be 409. The attributes are replaced by `IValidatableObject`, which requires both dates on create only (create unchanged); an edit leaves the dates to the handler. (2) `GetSprintCardsQueryHandler` set `TotalCount` to the size of the page, so the FR-631 confirmation (`PageSize = 1`) always said "1 issue". It now counts every matching issue before paging. Four Api tests in `SprintLifecycleApiTests` were red first (400 instead of 200 or 409; `totalCount` 1 instead of 2), then green. `ArrangeAsync` gained `withDates`. |
