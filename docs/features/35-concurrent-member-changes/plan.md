---
id: 35
title: Concurrent member changes keep a board's Admin
artifact: plan
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-08
created: 2026-12-08
spec: ./spec.md
---

# Plan: Concurrent member changes keep a board's Admin

## Approach

The three member-change handlers (`UpdateUserBoardAccessCommandHandler`, `RemoveUserBoardCommandHandler`, `RemoveWorkspaceMemberCommandHandler`) keep their checks, messages and order. They wrap the membership read, the Admin-rule check and the write in one transaction that first locks the workspace's row. They run the cache eviction and the email publish after it commits. This is the first use of [ADR 2026-12-08-check-then-write-rules-lock-the-owning-row](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md): lock, read, check, write, commit, then cache and messages. The Application layer gains a small contract, `IWorkspaceLock`, in `Contracts/Persistence`, because it has no EF Core reference (ADR rule 6). `Harmony.Infrastructure` implements it over the request's scoped `HarmonyContext`: `BeginTransactionAsync(ReadCommitted)`, then one provider-specific lock statement (ADR rule 3), and the repositories' own `SaveChangesAsync` calls join that transaction. Rule 5 of [ADR 2026-11-30](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) is unchanged: the rules stay in the handlers, and the authorization step still runs first. The tests follow the R-03 harness (`[BothProviders]`, class fixture databases, `TestData` seeders) and call the real handlers over the real repositories, with one `HarmonyContext` per request.

### Contract

```csharp
namespace Harmony.Application.Contracts.Persistence;

public interface IWorkspaceLock
{
    // Starts a Read Committed transaction on the request's HarmonyContext and locks the workspace's row first.
    Task<ILockedTransaction> BeginAsync(Guid workspaceId, CancellationToken cancellationToken);
}

public interface ILockedTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);   // disposing without a commit rolls back
}
```

### Handler shape (all three)

1. Unchanged up to the step before the membership read. The role change and the board removal take the board's `WorkspaceId` from the `BoardAccessFacts` they already read for the retrospective check. No endpoint moves a board between workspaces (spec, Terms), so reading the ID before the lock is safe. Facts are `null` only for an unknown board, which the authorization step already refuses. If they are `null` anyway, the handler answers with today's non-member answer and takes no lock.
2. `await using var transaction = await _workspaceLock.BeginAsync(workspaceId, ct);`
3. Today's read, check and write, unchanged. A refusal returns from inside the block, so disposal rolls back.
4. `await transaction.CommitAsync(ct);` once the write's row count is above 0.
5. After the block: the cache eviction, the reads for the response and email (`GetBoardAccessMember`, `BoardRepository.GetAsync`), and the publish.

The workspace removal takes the lock **before** `WorkspaceRepository.GetAsync`. Its status and creator checks then read the workspace under the lock, and a concurrent status change has either committed or waits.

### Lock statement (`WorkspaceLock`)

- PostgreSQL: `SELECT 1 FROM "Workspaces" WHERE "Id" = @id FOR NO KEY UPDATE`
- SQL Server: `SELECT 1 FROM [Workspaces] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = @id`
- The table and column names come from the EF model (`IEntityType.GetTableName()`, `GetSchema()`, `ISqlGenerationHelper.DelimitIdentifier`), not from literals. The provider comes from `Database.IsNpgsql()` / `IsSqlServer()`. Any other provider throws `NotSupportedException`.
- The statement runs as a parameterised `Database.ExecuteSqlRawAsync`, with no string-concatenated values.

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Core/Harmony.Application/Contracts/Persistence/IWorkspaceLock.cs` | new | The contract above: `IWorkspaceLock` and `ILockedTransaction` (ADR rule 6). |
| `src/Infrastructure/Harmony.Infrastructure/Persistence/WorkspaceLock.cs` | new | The EF Core implementation: Read Committed transaction plus the provider's lock statement (ADR rules 2 and 3). |
| `src/Infrastructure/Harmony.Infrastructure/Extensions/ServiceCollectionExtensions.cs` | modify | `AddScoped<IWorkspaceLock, WorkspaceLock>()` in `AddSqlServerRepositories`. The Api calls it for both providers despite its name, and it is the only host that runs these handlers. |
| `src/Core/Harmony.Application/Features/Boards/Commands/UpdateUserBoardAccess/UpdateUserBoardAccessCommandHandler.cs` | modify | Handler shape above (FR-501, FR-502, FR-503, FR-508). |
| `src/Core/Harmony.Application/Features/Boards/Commands/RemoveUserBoard/RemoveUserBoardCommandHandler.cs` | modify | Handler shape above; the email publish moves after the commit (NFR-504). |
| `src/Core/Harmony.Application/Features/Workspaces/Commands/RemoveMember/RemoveWorkspaceMemberCommandHandler.cs` | modify | Handler shape above, with the lock taken before the workspace read (FR-504, FR-505). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/TestDatabase.cs` | modify | `CreateContext<TContext>(params IInterceptor[] interceptors)` adds interceptors after `ProviderSetup.For`, so `ProviderSetupParityTests` stays unchanged. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/PauseAtFirstWriteInterceptor.cs` | new | A `DbCommandInterceptor` (reader and non-query, sync and async). On the first command whose text contains an `UPDATE` or `DELETE` of `UserBoards` or `UserWorkspaces`, it completes a `Paused` task and awaits a `Release` task. It arms once (NFR-502). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/LockWaitProbe.cs` | new | `IsWaitingOnWorkspaceRowAsync(backendId)` on its own connection to the test database, per provider (see Deviations, 2026-12-08). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/BoundedWait.cs` | new | `ForAsync(Task, what)` uses `Task.WaitAsync(10 s)`. `UntilAsync(Func<Task<bool>>, what)` polls a condition on a `PeriodicTimer` within the same 10 s bound. Both fail with a message that names what they waited for (NFR-502). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/MemberChangeRequest.cs` | new | One request: its own `HarmonyContext` (optionally with the pause interceptor), its connection opened up front so `BackendId` (`pg_backend_pid()` / `@@SPID`) is known, and stand-ins. Methods `ChangeRoleAsync`, `RemoveFromBoardAsync` and `RemoveFromWorkspaceAsync` build the real handler over real repositories and return its `Result`. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/RecordingNotificationsPublisher.cs` | new | Keeps every published notification and whether the request's `Database.CurrentTransaction` was open at the call (FR-506, NFR-504). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/RecordingCacheService.cs` | new | Pass-through cache that records `RemoveAsync` keys and whether the transaction was open (NFR-504). |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/FormattingLocalizer.cs` | new | `IStringLocalizer<T>` that returns `string.Format(name, args)`, as the Api's localizer does without resources, so messages are asserted exactly. |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/ReadCommittedSnapshotDatabaseFixture.cs` | new | Fresh migrated database. On SQL Server it runs `ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE`; on PostgreSQL it leaves the database as is (NFR-505). |
| `tests/Harmony.Infrastructure.IntegrationTests/MemberChanges/BoardAdminRaceTests.cs` | new | US1: FR-501, FR-502, FR-503 (4 cases), with FR-506 and NFR-504 assertions. |
| `tests/Harmony.Infrastructure.IntegrationTests/MemberChanges/WorkspaceRemovalRaceTests.cs` | new | US2: FR-504 (4 cases), FR-505 (2 cases), with FR-506 and NFR-504 assertions. |
| `tests/Harmony.Infrastructure.IntegrationTests/MemberChanges/NonCompetingMemberChangeTests.cs` | new | US3: FR-507, FR-508 (2 cases), FR-509. |
| `tests/Harmony.Infrastructure.IntegrationTests/MemberChanges/WorkspaceLockTests.cs` | new | NFR-509 (reads and FK inserts do not wait), NFR-506 (timeout fails, stores and publishes nothing). |
| `tests/Harmony.Infrastructure.IntegrationTests/MemberChanges/SnapshotReadsMemberChangeTests.cs` | new | NFR-505: FR-503's first case on the snapshot fixture. |
| `docs/architecture/overview.md` | modify | NFR-508: the "Rules in the handlers" bullet (line 112) says the Admin rule is checked and stored under the workspace lock, and that a workspace edit, rename or status change may wait for it. The decision index gains a row for the ADR. |
| `docs/roadmap.md` | modify | NFR-508: the R-23 notes say its unit of work must keep or replace the workspace lock and may revise the ADR. "Later" gains Flagged concerns 2 and 3. Issue and Status columns for #35. |
| `docs/features/35-concurrent-member-changes/plan.md` | modify | Tick tasks, red-run output (NFR-501), deviations. |

Shared hot spots: `Harmony.Infrastructure/Extensions/ServiceCollectionExtensions.cs` (one line), `docs/roadmap.md` and `overview.md`. No `Directory.Packages.props` change, no migration, no snapshot change, no `Program.cs` change.

## Tasks

Tasks run in order. No task is `[P]`: T2 to T5 share the harness, and T4 depends on T3.

- [x] **T1** Harness - covers NFR-502 - files: `Harness/TestDatabase.cs`, `PauseAtFirstWriteInterceptor.cs`, `LockWaitProbe.cs`, `BoundedWait.cs`, `MemberChangeRequest.cs`, `RecordingNotificationsPublisher.cs`, `RecordingCacheService.cs`, `FormattingLocalizer.cs`. `MemberChangeRequest` builds the handlers with **today's** constructors. Proof: compiles; exercised by T2. No test of its own, because T2's first test (`RoleChange_WhileFirstHoldsLock_WaitsOnWorkspaceRow`) is the probe's smoke check on both providers.
- [x] **T2** Red: the concurrency tests, run against today's code - covers FR-501 to FR-509, FR-506, NFR-501, NFR-502, NFR-504 - files: `MemberChanges/BoardAdminRaceTests.cs`, `WorkspaceRemovalRaceTests.cs`, `NonCompetingMemberChangeTests.cs`. Each case is its own `[BothProviders]` method, as `HarnessConventionTests` requires (no `InlineData`), with a shared private `RunCompetingAsync(first, second)`:
  1. Start the first request with the pause interceptor and await `Paused` (bounded).
  2. Start the second request.
  3. Await `WhenAny(second finished, probe says waiting on the Workspaces row)` (bounded).
  4. Release the first, then await both (bounded).
  5. Assert the envelopes, the stored rows (read from a fresh context), and the recording publisher and cache.
  Every concurrency test carries `Requirement=NFR-502` as a second trait, and the US1/US2 race tests carry `NFR-501`. Expected red on both providers: the 10 NFR-501 cases plus FR-501, FR-502 and both FR-508 cases (today one of them ends in a `DbUpdateConcurrencyException`). Expected green: FR-507, FR-509 (regression guards). The failing run's output is pasted into Proof below (NFR-501). T1 and T2 are committed on their own, red, as `test(member-changes): competing member changes leave a board without an Admin` (decided with chsakell on 2026-12-08). CI is red on that commit while the PR is a draft.
  Proof: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true --filter-trait "Requirement=NFR-501"` fails 20 tests (10 cases x 2 providers).
- [x] **T3** `IWorkspaceLock` and `WorkspaceLock`, with DI - covers NFR-509, ADR rules 2 and 3 - files: `Contracts/Persistence/IWorkspaceLock.cs`, `Harmony.Infrastructure/Persistence/WorkspaceLock.cs`, `Harmony.Infrastructure/Extensions/ServiceCollectionExtensions.cs`, `MemberChanges/WorkspaceLockTests.cs`. Proof (red: does not compile; then green):
  - `WorkspaceLock_Held_PlainReadOfWorkspaceAndBoardsDoesNotWait`: `WorkspaceRepository.GetAsync` and `UserWorkspaceRepository.GetUserWorkspaceBoardsQuery`, from another context.
  - `WorkspaceLock_Held_BoardCreateAndWorkspaceMemberInsertDoNotWait`: `BoardRepository.CreateAsync` and `UserWorkspaceRepository.CreateAsync`.
  - `WorkspaceLock_HeldByOther_SecondBeginWaitsOnWorkspaceRow`: probe plus not completed; completes after the holder disposes.
  Each wait is bounded at 10 s.
- [x] **T4** Green: the three handlers use the lock; the harness passes `new WorkspaceLock(context)` - covers FR-501 to FR-509, NFR-504, NFR-506 - files: the three handlers, `Harness/MemberChangeRequest.cs`, `MemberChanges/WorkspaceLockTests.cs`. Test assertions from T2 do not change; only the harness wiring does.
  - Add `RoleChange_LockWaitTimesOut_FailsAndStoresNothing` (NFR-506): a holder keeps the lock, the request context gets `SetCommandTimeout(2)`, and the handler throws within the bound. Afterwards the role is unchanged and the publisher and cache recorded nothing.
  - Proof: T2's run filtered by `NFR-501`, `NFR-502` and `Requirement=FR-50x` is all green on both providers, plus the NFR-506 test.
- [x] **T5** Snapshot reads - covers NFR-505 - files: `Harness/ReadCommittedSnapshotDatabaseFixture.cs`, `MemberChanges/SnapshotReadsMemberChangeTests.cs`. Proof: `RoleChanges_CompetingUnderSnapshotReads_SecondIsRefused`. It needs `[BothProviders]` by convention: on SQL Server it runs with `READ_COMMITTED_SNAPSHOT ON`, and on PostgreSQL on a plain database, whose Read Committed already reads row versions. Both runs are green.
- [x] **T6** Documentation - covers NFR-508 - files: `docs/architecture/overview.md`, `docs/roadmap.md`. Proof: review in the PR. No harmony-docs change (NFR-508, NFR-507).
- [x] **T7** Full proof - covers NFR-502 (20 runs), NFR-503, NFR-507 - files: `plan.md` (Proof filled in). Proof: every command under Proof below.

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-501 | T2, T4 | `BoardAdminRaceTests.RoleChange_WhileFirstHoldsLock_WaitsOnWorkspaceRow`, `WorkspaceLockTests.WorkspaceLock_UnknownWorkspace_ThrowsAndLeavesNoTransaction` (second review) |
| FR-502 | T2, T4 | `BoardAdminRaceTests.Demotion_AfterWaiting_CountsStoredAdminsAndIsRefused` |
| FR-503 | T2, T4 | `BoardAdminRaceTests.DemoteThenDemote_SecondIsRefused`, `RemoveThenRemove_SecondIsRefused`, `DemoteThenRemove_SecondIsRefused`, `RemoveThenDemote_SecondIsRefused` |
| FR-504 | T2, T4 | `WorkspaceRemovalRaceTests.WorkspaceRemovalThenDemote_DemoteIsRefused`, `WorkspaceRemovalThenBoardRemoval_BoardRemovalIsRefused`, `DemoteThenWorkspaceRemoval_WorkspaceRemovalIsRefused`, `BoardRemovalThenWorkspaceRemoval_WorkspaceRemovalIsRefused` (the first two name Flagged concern 2 in a comment) |
| FR-505 | T2, T4 | `WorkspaceRemovalRaceTests.TwoWorkspaceRemovals_OneBoard_SecondIsRefused`, `TwoWorkspaceRemovals_TwoBoards_SecondCountsTwoBoards` |
| FR-506 | T2, T4 | Every FR-503 to FR-505 test also carries `FR-506` and asserts stored rows and the recording publisher (one email for a first board or workspace removal, none for a role change, none for the refused request) |
| FR-507 | T2, T4 | `NonCompetingMemberChangeTests.TwoDemotions_FourAdmins_BothAreStored` |
| FR-508 | T2, T4 | `NonCompetingMemberChangeTests.WorkspaceRemovalThenDemoteOfSameUser_AnswersNotMember`, `BoardRemovalThenRemovalOfSameUser_AnswersNotMember` |
| FR-509 | T2, T4 | `NonCompetingMemberChangeTests.RoleChange_OtherWorkspaceLocked_DoesNotWait` |
| NFR-501 | T2, T4 | The 10 FR-503 to FR-505 tests carry `NFR-501`; red output pasted in Proof |
| NFR-502 | T1, T2, T7 | Every concurrency test carries `NFR-502`; 20 consecutive runs (Proof) |
| NFR-503 | T7 | Existing `FR-225`, `FR-234`, `FR-233`, `FR-214` tests, unchanged (filtered runs) |
| NFR-504 | T2, T4 | FR-503 and FR-504 tests also carry `NFR-504` and assert that no cache or publisher call saw an open transaction; `CancelledAfterCommitTests` (second review) prove the eviction and the email still run when the request is cancelled as its commit lands |
| NFR-505 | T5 | `SnapshotReadsMemberChangeTests.RoleChanges_CompetingUnderSnapshotReads_SecondIsRefused`; no migration (`git diff` shows no `Migrations` change) |
| NFR-506 | T4 | `WorkspaceLockTests.RoleChange_LockWaitTimesOut_FailsAndStoresNothing`, `RoleChange_DatabaseEndsWaitingSession_FailsAndStoresNothing` (second review) |
| NFR-507 | T7 | Api tests green unchanged; `authorization-matrix.md` unchanged |
| NFR-508 | T6 | Doc review in the PR |
| NFR-509 | T3 | `WorkspaceLockTests.WorkspaceLock_Held_PlainReadOfWorkspaceAndBoardsDoesNotWait`, `WorkspaceLock_Held_BoardCreateAndWorkspaceMemberInsertDoNotWait` |

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **Riskiest: the lock-wait probe.** For the first waiter, PostgreSQL holds a **granted** `tuple` lock on `Workspaces` and waits on the holder's `transactionid`. The spec's original wording (an ungranted `Workspaces` row) would never fire, and every test would time out. | High if unhandled / all tests red | NFR-502 is amended (see Deviations). The probe checks that the backend has `pg_stat_activity.wait_event_type = 'Lock'` **and** a `tuple` lock on `"Workspaces"::regclass`. T2's first test proves the probe on both providers before the other cases are written. |
| The pause interceptor misses the write on one provider (EF batches the save differently, or SQL Server prefixes `SET IMPLICIT_TRANSACTIONS OFF; SET NOCOUNT ON;`). | Medium / test hangs to bound | Match on `UPDATE`/`DELETE` plus the table name anywhere in the command text, case-insensitive. Never match the lock `SELECT`. A missed pause fails with "waited for first request to pause". |
| A retrying execution strategy added later makes `BeginTransactionAsync` throw. | Low / every member change 500s | ADR rule 6. `ProviderSetupParityTests` forces the test configuration to follow the host, so these tests would fail at once. |
| Workspace edit, rename and status change wait for a member change, and member changes in a workspace run one at a time. | Certain / milliseconds | Accepted (Flagged concern 4). NFR-504 keeps only database calls inside the lock. |
| Deadlock with another writer. | Low | Every member change takes one lock first. No code path writes `Workspaces` after `UserBoards`/`UserWorkspaces` in one transaction, because every other repository saves alone. Workspace writes are single statements. |
| On SQL Server (locking Read Committed), the authorization step of a waiting request can wait on the first request's uncommitted `UserBoards` row lock. | Low / benign | It then reads the committed role. That is stricter than Flagged concern 2's window, not looser. No deadlock, because the first never waits on the second. |
| A refusal inside the block leaves the context with tracked changes. | Low | The handlers return right after refusing, and the context is request-scoped. No later save happens in the request. |
| CI time: about 25 new tests x 2 providers, each with two contexts. | Low | Bounded waits. Expected under a minute on top of today's job. |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Delegate contract: `RunAsync(workspaceId, Func<Task<Result<T>>> work)` | Hides the commit inside a lambda that must also report "commit or roll back". The handlers' early returns become tuples. The disposable scope keeps today's early-return code and makes the commit point visible. |
| A Mediator pipeline behaviour that wraps the three commands in the locked transaction | The cache eviction and publish live inside the handlers, so the behaviour would commit after them (breaks NFR-504). It also needs per-command workspace resolution and pre-empts R-23's unit of work. |
| Lock inside the repositories (`GetUserBoardForUpdate`) | Splits one rule's boundary across repositories. The handler owns the order "lock, read, check, write" (ADR rule 1). |
| Literal table names in the lock SQL | The EF model already knows them per provider. Reading them avoids a second source of truth. |
| A SQL Server-only test for NFR-505 | Breaks the FR-005 convention (`HarnessConventionTests`). Running it on both providers costs one fixture. |
| Api-level tests in `Harmony.Api.IntegrationTests` | Handler-level tests are where the interleaving can be forced per request context. The HTTP mapping is unchanged and stays proven there (NFR-507). |

The spec's design alternatives (Serializable, conditional write, version column, in-process lock, per-board locks) are not repeated here.

## Migration and rollback

- No migration on either provider (NFR-505), and no data change.
- No feature flag. Rollback means reverting the PR's merge commit and redeploying the Api. Nothing stored depends on the change.
- Order: the Api only; no other service changes.

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` - ends with `0 Error(s)`; code warnings not above `WARNING_BASELINE` in `.github/workflows/ci.yml`; no new NU19xx.
- Test: `dotnet test --solution Harmony.slnx` - all green.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` - all green on both providers.
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` - all green (NFR-507).
- Regression (NFR-503): the integration and Api test commands with `--filter-trait "Requirement=FR-225"`, `"Requirement=FR-234"`, `"Requirement=FR-233"`, `"Requirement=FR-214"` - green; `git diff develop --stat -- tests/` shows no change to existing test files except `Harness/TestDatabase.cs`.
- Contract (NFR-507): `git diff --exit-code develop -- tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` - exit 0.
- Determinism (NFR-502): 20 consecutive green runs:
  `1..20 | % { dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true --filter-trait "Requirement=NFR-502"; if ($LASTEXITCODE) { throw "run $_ failed" } }`
- No schema change (NFR-505): `git diff develop --stat -- src/Infrastructure/Harmony.Persistence.Migrations.*` - empty.
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit 0.
- Every FR-501 to FR-509 and NFR-501 to NFR-509 ID has a passing test tagged with it, except NFR-508 (documentation, reviewed in the PR) and NFR-503/NFR-507 (proved by unchanged existing suites).
- **Red run (NFR-501, T2):** against today's handlers, on 2026-12-08. `--filter-trait "Requirement=NFR-501"` failed all 20 (10 cases x 2 providers):

  ```text
  failed WorkspaceRemovalRaceTests.BoardRemovalThenWorkspaceRemoval_WorkspaceRemovalIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.BoardRemovalThenWorkspaceRemoval_WorkspaceRemovalIsRefused(provider: SqlServer)
  failed BoardAdminRaceTests.DemoteThenRemove_SecondIsRefused(provider: SqlServer)
  failed WorkspaceRemovalRaceTests.WorkspaceRemovalThenDemote_DemoteIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.WorkspaceRemovalThenDemote_DemoteIsRefused(provider: SqlServer)
  failed BoardAdminRaceTests.DemoteThenRemove_SecondIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.WorkspaceRemovalThenBoardRemoval_BoardRemovalIsRefused(provider: SqlServer)
  failed BoardAdminRaceTests.RemoveThenRemove_SecondIsRefused(provider: SqlServer)
  failed WorkspaceRemovalRaceTests.WorkspaceRemovalThenBoardRemoval_BoardRemovalIsRefused(provider: PostgreSql)
  failed BoardAdminRaceTests.RemoveThenRemove_SecondIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.TwoWorkspaceRemovals_OneBoard_SecondIsRefused(provider: SqlServer)
  failed BoardAdminRaceTests.RemoveThenDemote_SecondIsRefused(provider: SqlServer)
  failed WorkspaceRemovalRaceTests.TwoWorkspaceRemovals_OneBoard_SecondIsRefused(provider: PostgreSql)
  failed BoardAdminRaceTests.RemoveThenDemote_SecondIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.DemoteThenWorkspaceRemoval_WorkspaceRemovalIsRefused(provider: SqlServer)
  failed BoardAdminRaceTests.DemoteThenDemote_SecondIsRefused(provider: SqlServer)
  failed WorkspaceRemovalRaceTests.DemoteThenWorkspaceRemoval_WorkspaceRemovalIsRefused(provider: PostgreSql)
  failed BoardAdminRaceTests.DemoteThenDemote_SecondIsRefused(provider: PostgreSql)
  failed WorkspaceRemovalRaceTests.TwoWorkspaceRemovals_TwoBoards_SecondCountsTwoBoards(provider: SqlServer)
  failed WorkspaceRemovalRaceTests.TwoWorkspaceRemovals_TwoBoards_SecondCountsTwoBoards(provider: PostgreSql)
  Test run summary: Failed!
    total: 20
    failed: 20
    succeeded: 0
  ```

  The whole `MemberChanges` namespace: 32 tests, 28 failed and 4 passed. The failures are the 20 above plus FR-501, FR-502 and both FR-508 cases on both providers (one FR-508 case fails with `DbUpdateConcurrencyException`, as planned). The passes are FR-507 and FR-509 on both providers. Every failure is an assertion on the result or on `SecondWaited`; no bounded wait timed out.
- **Green run (T7, 2026-12-08, on `ed7e3e07`):**
  - Build (`--no-incremental`): `576 Warning(s)`, `0 Error(s)`, which equals `WARNING_BASELINE: 576`. No NU19xx.
  - Test: `total: 437, failed: 0`.
  - Integration tests: `total: 175, failed: 0` (133 before this feature, plus 42 new).
  - Api tests: `total: 859, failed: 0`.
  - Determinism (NFR-502): 20 consecutive runs filtered by `Requirement=NFR-502`, each `total: 36, failed: 0`.
  - Regression (NFR-503), integration / Api: FR-225 2 / 2, FR-234 2 / 2, FR-233 4 / 1, FR-214 0 / 271, all green. FR-214 is tagged only in the Api tests. Among existing test files, `git diff develop --stat -- tests/` changes only `Harness/TestDatabase.cs`.
  - Contract (NFR-507): `git diff --exit-code develop -- tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` exits 0.
  - No schema change (NFR-505): `git diff develop --stat -- src/Infrastructure/Harmony.Persistence.Migrations.*` is empty.
  - Format: `dotnet format Harmony.slnx --verify-no-changes --include` with the 21 `.cs` files changed against `develop` exits 0.
  - Traceability: every FR-501 to FR-509 ID and NFR-501, NFR-502, NFR-504, NFR-505, NFR-506 and NFR-509 has a passing test tagged with it. NFR-503, NFR-507 and NFR-508 are proved as stated above.

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-12-08 | T1 | **NFR-502 amended in `spec.md` with this plan (chsakell, 2026-12-08).** The approved text expected "a `pg_locks` row with `granted = false` on the `Workspaces` relation". That does not match how PostgreSQL waits on a row lock: the first waiter holds a granted `tuple` lock on the relation and waits on the holder's `transactionid`. The spec now names that condition (`wait_event_type = 'Lock'` plus a `tuple` lock on `Workspaces`). For SQL Server it names `sys.dm_tran_locks` (`request_status = 'WAIT'`, `KEY` resource of `Workspaces`) instead of parsing `sys.dm_exec_requests.wait_resource`. It also says a condition may be polled within its bound, which the probe does on a `PeriodicTimer`. |
| 2026-12-08 | T2 | The shared race steps live in a new file, `MemberChanges/MemberChangeRace.cs`, instead of a private `RunCompetingAsync` in each class, because all three test classes use them. It holds `MemberChangeRace.RunAsync` (the plan's steps 1 to 4), the `RaceOutcome` record, the `ShouldBeConflict` and NFR-504 assertions, and `MemberChangeWorkspace`: a seed of a workspace, its creator C and one board, with helpers that add Admins and read stored roles. |
| 2026-12-08 | T3 | The new namespace `Harmony.Infrastructure.Persistence` hides `Harmony.Persistence` from code inside `Harmony.Infrastructure.*` that names it relatively. One line did: `TestDatabase.CreateEmptyAsync` now names `Harmony.Persistence.DbContext.HarmonyContext` in full. No `src/` code was affected. `WorkspaceLock_HeldByOther_SecondBeginWaitsOnWorkspaceRow` also carries `FR-501` and `NFR-502`, because it proves the probe on both providers before T4. |
| 2026-12-08 | T5 | **NFR-505** runs on both providers (FR-005 convention): SQL Server with `READ_COMMITTED_SNAPSHOT ON`, PostgreSQL plain. |
| 2026-12-08 | T6 | `docs/roadmap.md` has no row for #35: like #34 and #38, it is a follow-up from a review, not one of the 30 items, so there are no Issue and Status columns to fill. The R-23 notes and the new "From #35" block under "Later" are the roadmap changes. |
| 2026-12-08 | Review | Changes from the pre-PR review. `RoleChange_LockWaitTimesOut_FailsAndStoresNothing` (NFR-506) now asserts that the failure is a command timeout (`SqlException` -2 on SQL Server, an inner `TimeoutException` on PostgreSQL) instead of accepting any exception. In `spec.md`, the Resolution column of Flagged concerns 2 and 3 now records that they were accepted with the spec's approval as the "From #35" follow-ups under "Later". The ADR was set to `accepted` too early, with this plan (a1701f8b). It is back to `proposed`, in the ADR and in the overview's decision index, until the code owner approves it in PR #55 (sdlc-adr; spec Flagged concern 1). |
| 2026-12-08 | Second review | Three nits from the second pre-PR review, fixed with chsakell's approval. **(1)** `WorkspaceLock.BeginAsync` reads the lock statement with `SqlQueryRaw<int>` instead of `ExecuteSqlRawAsync`, and throws `InvalidOperationException` (rolling back) when no workspace row was selected, because a missing row would lock nothing and leave member changes unserialized. Proof: `WorkspaceLockTests.WorkspaceLock_UnknownWorkspace_ThrowsAndLeavesNoTransaction` (red before: no exception). **(2)** NFR-506's "the database ends the transaction" now has its own test, `RoleChange_DatabaseEndsWaitingSession_FailsAndStoresNothing`: it ends the waiting session (`pg_terminate_backend` / `KILL`, new `Harness/DatabaseSession.cs`). It passed on first run: a coverage gap, not a defect. **(3)** `ILockedTransaction.CommitAsync()` takes no token and commits with `CancellationToken.None`, and the cache eviction after the commit gets `CancellationToken.None`, in all three handlers. Before, a request cancelled as its commit landed had its change stored but skipped the eviction (FR-243) and the email, and reported failure. Proof: `MemberChanges/CancelledAfterCommitTests.cs` (3 cases x 2 providers, red before with `OperationCanceledException`), using the new `Harness/CancelAfterCommitInterceptor.cs`. `RecordingCacheService` now throws on a cancelled token, as `ICacheService` allows. `MemberChangeRequest.StartAsync` takes any interceptors, and its three methods take a cancellation token. Not changed (disagreed): registering `IWorkspaceLock` in `AddSqlServerRepositories`, whose name is older than this change; and traits for NFR-503, NFR-507 and NFR-508, which are proven by the unchanged suites and doc review as the Coverage table says. |
