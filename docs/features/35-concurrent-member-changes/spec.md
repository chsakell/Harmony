---
id: 35
title: A board always keeps an Admin, even when member changes happen at the same time
artifact: spec
status: approved            # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-08            # <name>, <YYYY-MM-DD> - filled in when the sdlc:spec-approved label is added
created: 2026-12-08
intent: ./intent.md
---

# Spec: A board always keeps an Admin, even when member changes happen at the same time

## Summary

The Api stops letting two member changes that arrive together both pass the "another Admin remains" check. Each change that can take away a board's Admin first locks its workspace's row, then checks, then writes, and releases the lock when its change is stored. A second change in the same workspace waits, then checks the stored result of the first, and is refused with today's 409 and message if it would leave a board without an Admin. Messages, status codes, the database schema and the client do not change. The decision is recorded in a new ADR. The problem and its business case are in [intent.md](./intent.md).

Requirement IDs start at 501 so that their test traits do not collide with the IDs already used in the same test projects: #22 (`FR-0xx`), #25 (`FR-1xx`), #27 (`FR-2xx`), #44 (`FR-3xx`), and #5 and #46 (`FR-4xx`).

**Terms used in this spec**

- **Board roles:** each board member has one role: **Admin** (manages the board's members), **Member** (changes the board) or **Observer** (reads it). "Board member" means anyone with a role on the board; "Member" with a capital M is the role.
- **Workspace creator:** the user who created the workspace. Only they add or remove workspace members (access `workspace-creator`). Only a board Admin adds, re-roles or removes board members (access `board-admin`). Spec #27 defines both.
- **Authorization step:** the step that runs before every handler and refuses callers without the required access (ADR 2026-11-30). It reads access from the database on every request; access answers are not cached (overview, "Board and workspace access").
- **Member change:** one of the three requests that can take away a board's Admin. No other code path removes a board membership or changes a role (read from the code on 2026-12-08: Harmony has no user deletion or deactivation, and the administration endpoints change roles and permissions, not board memberships).
  - **Role change:** `PUT api/Board/{id}/members/{userId}/status` (`UpdateUserBoardAccessCommand`);
  - **Board removal:** `DELETE api/Board/{id}/members/{userId}` (`RemoveUserBoardCommand`);
  - **Workspace removal:** `POST api/Workspace/{id}/members/remove` (`RemoveWorkspaceMemberCommand`), which also removes the member's board memberships in that workspace (spec #27, FR-233).
- **Result envelope:** the body of every Api answer: `Succeeded`, `Messages` and `Code` (`ResultCode`). A handler's failed result with `ResultCode.Conflict` is answered as HTTP 409, and one with no code as HTTP 200 with `Succeeded=false` (`AccessRefusalFilter`, spec #27).
- **The Admin rule:** a board keeps at least one Admin.
  - A role change or board removal that would leave its board without an Admin fails with `ResultCode.Conflict` (409) and the **last-Admin message** `"A board must keep at least one Admin."` (spec #27, FR-225).
  - A workspace removal that would leave boards of the workspace without an Admin fails with `ResultCode.Conflict` (409) and the **board-count message**: `"Removing this member would leave 1 board without an Admin."` for one board, or `"Removing this member would leave N boards without an Admin."` for N > 1 (spec #27, FR-234).
  - Retrospective boards take their access from their parent board and have no members of their own, so they are outside the rule (#30).
- **The board's workspace:** the workspace that the board belongs to. No endpoint moves a board to another workspace (read from the code on 2026-12-08: nothing assigns `Board.WorkspaceId` after creation).
- **Workspace lock:** a lock that the database holds on the workspace's stored row, from the moment a member change takes it until that request's transaction ends. While one request holds it, every other member change in the same workspace waits for it. It is an update lock, not an exclusive one: plain reads of the workspace and the foreign-key checks of inserts that reference it do not wait for it (NFR-509). Writes to the workspace row itself (workspace edit, rename and status) do wait.
- **Competing changes:** two member changes in the same workspace that run at the same time, where each one alone keeps an Admin on every board, but both together would leave a board without one.
- **At the same time:** the second request starts before the first one has stored its change. The tests force this (NFR-502).
- **The first request:** in a test, the one the test starts first and pauses while it holds the workspace lock. It is therefore always the one that takes the lock first.
- **Stored:** committed to the Harmony database, so that every other request can read it.
- **Published message:** an email notification or a real-time (SignalR) notification sent through the broker. Today the board removal and the workspace removal each publish one email when they succeed, and the role change publishes nothing. None of the three publishes a real-time notification.
- **Write skew:** two transactions each read the same rows, each change a different row, and together break a rule that each one alone keeps. **Read Committed**, the default isolation level of both providers, does not prevent it. On SQL Server, `READ_COMMITTED_SNAPSHOT ON` makes Read Committed read row versions instead of waiting on locks.
- **Unit of work:** here, one database transaction in which a member change takes the workspace lock, reads, checks and writes. R-23 will define a general unit of work for all commands.
- **Test terms:** `[BothProviders]` runs one test once on SQL Server and once on PostgreSQL, in containers that Testcontainers starts. **Stand-ins** replace the current user, the cache, the broker publisher (a **recording publisher** that keeps what was published) and the localizer.
- **Spec #27 IDs used here:** FR-214 (a refused request changes nothing and publishes nothing), FR-224 and FR-226 (only workspace members can be added to a board), FR-225 (last Admin), FR-233 (workspace removal also removes board memberships), FR-234 (board-count rule), FR-243 (member lists are refreshed after a change). **R-23** is the roadmap item "Reliable messaging and transactions". The roadmap's **"Later"** list holds accepted items without a date.

## User stories

Stories are ordered by priority. Each one can be built, tested and demonstrated on its own.

### US1 - Two board Admins acting at once never leave their board without an Admin (P1)

As a board member, I want my board to keep an Admin even when two Admins change members at the same moment, so that my team can still manage its own board.

- **Why this priority:** it is the case reported in #35 (two Admins demote each other). It covers the role change and the board removal, the two requests that act on one board. Alone, it closes the race for every change made from a board's member list.
- **Independent test:** on both providers, a board with exactly two Admins; each pair of role changes and board removals in which each Admin acts on the other runs at the same time. The first succeeds, the second fails with `Conflict` and the last-Admin message, and the board keeps one Admin.

### US2 - Removing someone from the workspace never races a board's Admin changes (P2)

As a workspace creator, I want removing a member from the workspace to respect the Admin rule even while board Admins change members, so that no board in my workspace is left without an Admin.

- **Why this priority:** it needs a board Admin and the workspace creator to act within moments of each other, which is rarer than US1. It reuses the lock that US1 introduces.
- **Independent test:** on both providers, a board whose two Admins are X and A, with the workspace creator C. (a) C removes X from the workspace while X demotes or removes A, in both orders. (b) C removes X and A from the workspace in two requests at the same time. In each case the first succeeds, the second fails with the message of its rule, and the board keeps one Admin.

### US3 - Changes that do not compete behave as they do today (P3)

As anyone who manages members, I want changes that do not compete to go ahead as they do today, so that the fix costs nothing in normal use.

- **Why this priority:** a guard against the fix refusing or breaking changes it should not touch. It proves nothing new on its own, but it keeps US1 and US2 honest.
- **Independent test:** two member changes in the same workspace that together keep an Admin on every board both succeed, one after the other. Member changes in two different workspaces never wait for each other. A request whose target was removed by the first request gets today's "not a member" answer instead of a 500. The existing FR-225, FR-234, FR-233 and FR-214 tests pass unchanged.

The only behaviour that changes for non-competing requests: member changes in the same workspace now run one at a time, and a workspace edit, rename or status change waits while a member change in that workspace holds the lock. Each wait lasts as long as the other request's transaction, which makes only database calls (NFR-504).

## Functional requirements

The system named in every requirement is "the Harmony Api". "409" means a failed result with `ResultCode.Conflict`, which the Api answers with HTTP 409.

| ID | Requirement | Story |
|---|---|---|
| FR-501 | When a member change starts, the Harmony Api shall take the workspace lock of the board's workspace (for a workspace removal, of that workspace) before it reads the membership it changes and checks the Admin rule, and release it only after its change is stored or refused. | US1, US2 |
| FR-502 | While another member change holds the workspace lock, when a member change in the same workspace starts, the Harmony Api shall read the membership and check the Admin rule against the stored result of the earlier change. | US1, US2 |
| FR-503 | If two role changes or board removals on the same board compete (each Admin demotes or removes the other, in any of the four combinations), then the Harmony Api shall store the first and refuse the second with 409 and the last-Admin message. | US1 |
| FR-504 | If a workspace removal and a role change or board removal compete, then the Harmony Api shall store the first and refuse the second with 409 and the message of the second's own rule: the last-Admin message for a role change or board removal, the board-count message for a workspace removal. | US2 |
| FR-505 | If two workspace removals in the same workspace compete, then the Harmony Api shall store the first and refuse the second with 409 and the board-count message, where N counts the boards that the second removal would leave without an Admin. | US2 |
| FR-506 | When a member change is refused under FR-503 to FR-505, the Harmony Api shall store nothing for it and publish no message for it. | US1, US2 |
| FR-507 | When two member changes in the same workspace run at the same time and together keep at least one Admin on every board of the workspace, the Harmony Api shall store both. | US3 |
| FR-508 | If a role change or board removal names a board member whom an earlier member change in the same workspace has removed while the later request waited, then the Harmony Api shall answer it as it answers today for a user who is not a member of the board, and store nothing for it. | US3 |
| FR-509 | While a member change holds the workspace lock of one workspace, when a member change in another workspace starts, the Harmony Api shall complete it without waiting for that lock. | US3 |

### Acceptance scenarios

Every scenario that names two requests runs on SQL Server and on PostgreSQL. It forces the interleaving as NFR-502 describes: the first request is paused at its first write, after its Admin-rule check; the second starts while it is paused; the first is released once the second has finished or is waiting on the workspace lock. The tests call the handlers, so they assert the result envelope: "200" means `Succeeded=true`, and "409" means `Succeeded=false` with `ResultCode.Conflict` and the exact message. The HTTP mapping is unchanged and stays proven by the Api tests (NFR-507).

- **FR-501** - Given a board whose only Admins are A and B, when A's role change for B is paused at its write, then B's role change for A is reported by the database as waiting on a lock on the `Workspaces` row of the board's workspace (not on a `UserBoards` row), and it stays waiting until A's request is released.
- **FR-502** - Given a board whose only Admins are A and B, when A's demotion of B is paused and B's demotion of A starts and waits, then after A's request is released and stored, B's request counts one Admin (A) and fails with 409 and the last-Admin message, although the board had two Admins when B's request started.
- **FR-503** (one test case per line; a board whose only Admins are A and B; A's request is the first):
  - A demotes B to Member; B demotes A to Member. A's answers 200, B's 409 with the last-Admin message; A is the board's only Admin.
  - A removes B from the board; B removes A from the board. Same answers; A is the only Admin.
  - A demotes B; B removes A. Same answers; A is the only Admin.
  - A removes B; B demotes A. Same answers; A is the only Admin.
- **FR-504** (one test case per line; a board whose only Admins are X and A; the workspace creator C is not a board member):
  - C removes X from the workspace first; X then demotes A. C's answers 200, X's 409 with the last-Admin message; A is the only Admin.
  - C removes X from the workspace first; X then removes A from the board. C's answers 200, X's 409 with the last-Admin message; A is the only Admin.
  - X demotes A first; C then removes X from the workspace. X's answers 200, C's 409 with `"Removing this member would leave 1 board without an Admin."`; X is the only Admin and still a workspace member.
  - X removes A from the board first; C then removes X from the workspace. Same answers as the line above.
  - The first two lines run X's request after X has left the workspace. They expect 409 because the authorization step let X in before X's request waited (Flagged concern 2). These two tests name concern 2 in a comment, so that a fix for it changes their expectation on purpose.
- **FR-505** -
  - Given a board whose only Admins are X and A, when C removes X and C removes A from the workspace at the same time, then the first answers 200, the second 409 with `"Removing this member would leave 1 board without an Admin."`, and the board keeps exactly one Admin.
  - Given two boards in the workspace, each with only X and A as Admins, when C removes X and C removes A at the same time, then the first answers 200, the second 409 with `"Removing this member would leave 2 boards without an Admin."`, and each board keeps exactly one Admin.
- **FR-506** - Given any refused second request in the FR-503 to FR-505 scenarios, then the board and workspace memberships are exactly as the first request left them, and the recording publisher holds no message for the refused request. It holds one email for a first request that was a board removal or a workspace removal, and none for one that was a role change, as today.
- **FR-507** - Given a board with four Admins A, B, D and E, when A demotes D and B demotes E at the same time, then both answer 200 and A and B are the board's Admins.
- **FR-508** (one test case per line; a board with three Admins A, B and X; the first request is paused while A's starts and waits):
  - C removes X from the workspace first; A then demotes X. C's answers 200; A's answers today's non-member answer (HTTP 200 with `Succeeded=false`, no code, and `"User isn't member of the board"`), not a 500.
  - B removes X from the board first; A then removes X from the board. B's answers 200; A's answers today's non-member answer with `"User doesn't belong to board"`, not a 500.
  - In both, no row for X remains on the board and the recording publisher holds no message for A's request.
- **FR-509** - Given two workspaces W1 and W2, each with a board that has two Admins, when a role change on W1's board is paused while it holds W1's workspace lock, then a role change on W2's board answers 200 before the W1 request is released.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-501 | Correctness | Every competing pair in the intent's success measures is tested on SQL Server and on PostgreSQL in `Harmony.Infrastructure.IntegrationTests` (`[BothProviders]`): FR-503's four cases, FR-504's four cases and FR-505's two cases. Each ends with at least one Admin on every board. Before the fix, each of these tests fails on both providers. The output of that failing run is pasted in `plan.md`'s proof section and in the pull request. |
| NFR-502 | Test determinism | The tests force the interleaving instead of relying on timing. The first request is paused at its first write command (an `UPDATE` or `DELETE` of `UserBoards` or `UserWorkspaces`; for a workspace removal, the first command of its save) by a database-command interceptor that only the tests register. The test releases it only after the second request has either finished or is reported by the database as waiting on a lock on the workspace's row: on PostgreSQL, the second request's backend has `pg_stat_activity.wait_event_type = 'Lock'` and holds a `tuple` lock on the `Workspaces` relation in `pg_locks` (a row-lock waiter holds the tuple lock and waits on the holder's transaction ID, so no `Workspaces` row shows `granted = false`); on SQL Server, the second request's session has a `sys.dm_tran_locks` request with `request_status = 'WAIT'` on a `KEY` resource of the `Workspaces` table. No test uses a fixed delay (`Task.Delay`, `Thread.Sleep`) as synchronization; a condition may be polled within its bound. Every wait is on a condition with a bound of 10 seconds, shorter than the command timeout (NFR-506), after which the test fails with a message naming what it waited for. The concurrency tests pass 20 consecutive local runs on both providers before the pull request is marked ready, and on every CI run. |
| NFR-503 | Regression | The existing tests tagged FR-225, FR-234, FR-233 and FR-214 pass without any change to them (filtered with `--filter-trait` in the Api tests and the integration tests). |
| NFR-504 | Performance | While a request holds the workspace lock, it calls nothing but the Harmony database. The board member list cache eviction (spec #27, FR-243) and the email publish happen after the transaction commits. The FR-503 and FR-504 tests check this: their cache and publisher stand-ins record whether the request's transaction was still open when they were called, and fail if it was. |
| NFR-505 | Compatibility | No change to the database schema, so no migration on either provider. The lock works at Read Committed, the default of both providers, and also on SQL Server with `READ_COMMITTED_SNAPSHOT ON` (the Azure SQL default). FR-503's first case is also run on a SQL Server test database with that option on. |
| NFR-506 | Failure | A member change waits for the workspace lock at most the database command timeout (30 seconds, today's default on both providers). If the wait times out, or the database ends the transaction, the request fails as an unexpected error does today (HTTP 500), and stores and publishes nothing. Tested on both providers: the test holds the workspace lock from its own connection, runs a role change with a 2-second command timeout, and checks that it fails and that nothing was stored or published. |
| NFR-507 | Contract | Status codes, response bodies, messages and the authorization matrix do not change. No line of `authorization-matrix.md` changes, and the Api tests (`-p:HarmonyIntegrationTests=true`) pass unchanged. |
| NFR-508 | Documentation | Updated with this feature, in this repository's pull request: <br>- **A new ADR** (Flagged concern 1). <br>- **`docs/architecture/overview.md`:** the "Rules in the handlers" bullet says that the Admin rule is checked and stored under the workspace lock, and that a workspace edit, rename or status change may wait for it. The decision index gains the ADR. <br>- **`docs/roadmap.md`:** R-23's notes say that its unit of work must keep the workspace lock or replace it, and may revise this feature's ADR. The "Later" list gains the follow-ups accepted from Flagged concerns 2 and 3. <br>**In `c:\repos\harmony-docs`:** no change, because no user-visible behaviour changes (intent, Affected systems; NFR-507). |
| NFR-509 | Compatibility | The workspace lock does not make plain reads of the workspace row, or foreign-key checks on it, wait. A board can be created in the workspace, and the workspace's boards can be read, while a member change holds its lock. Tested on both providers. This fixes the lock mode: `FOR NO KEY UPDATE` on PostgreSQL (`FOR UPDATE` would also block the foreign-key checks of inserts into `Boards` and `UserWorkspaces`), and `UPDLOCK, ROWLOCK` on SQL Server (an update lock, which shared locks do not wait for). |

## Design

The decision behind this design is recorded in [ADR 2026-12-08-check-then-write-rules-lock-the-owning-row](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md) (proposed; Flagged concern 1). Its general rule: a rule that counts or reads stored rows and then writes takes a lock on one row that owns all the rows it reads, before it reads, and holds it until it commits. The workspace lock for member changes is its first use, and later rules (such as Flagged concern 3's) follow the same rule. It does not change [ADR 2026-11-30-board-and-workspace-membership-authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md): rule 5 ("rules that need stored data stay in the handlers") still holds, and the new ADR says how such a rule is made safe against concurrent requests.

### Chosen approach and why

The Admin rule is a "count, then write" rule across several rows (the board's Admin rows). Two requests that each change a different row can both count before either writes. This is a write skew, which Read Committed does not prevent on either provider. The options evaluated (intent, Open questions) were decided with chsakell on 2026-12-08:

| Option | Result | Why (not) chosen |
|---|---|---|
| **Lock the workspace's row, then check and write, in one Read Committed transaction** | **Chosen.** The second request waits, then reads the first one's stored result and is refused by today's code path with today's message. | Every member change takes the same single lock first, so these requests cannot deadlock each other. Same behaviour on both providers. No schema change, no retry. The waiting request's outcome is the refusal it would get from the Admin rule had it started later. The timing can be forced in a test. The board's workspace covers all three member changes, including a workspace removal, which touches several boards. |
| A conditional write ("delete or demote only if another Admin remains") as one statement | Rejected. | On PostgreSQL at Read Committed, each statement's sub-query reads a snapshot taken before the other request's uncommitted write, so both still go ahead. On SQL Server it depends on the snapshot setting (NFR-505). It does not cover the workspace removal, which writes several rows. |
| Serializable isolation for the check and the write | Rejected. | The database aborts one of the two (deadlock 1205 on SQL Server, serialization failure 40001 on PostgreSQL). Harmony would need a retry that recognizes provider-specific errors, and the database, not the order of arrival, would choose which request loses. |
| A version column on Board or Workspace, used as a concurrency token (optimistic) | Rejected. | Needs a migration on both providers that self-hosters apply on upgrade, and a retry or a new refusal for the losing save. |
| An in-process lock, as SourceControl's webhook does (#40) | Rejected. | Does not hold across more than one Api instance. |
| Lock each affected board's row, in Id order | Rejected. | Finer, but a workspace removal would lock every board of the workspace in a fixed order. Member changes are rare and short, so one workspace lock costs nothing users notice (NFR-504) and is simpler to get right. |

### Components affected

- **`Harmony.Application`:** the three member-change handlers run their membership read, Admin-rule check and write inside one unit of work that holds the workspace lock. The Application layer gains a contract for that unit, because it has no EF Core reference. The cache eviction and the email publish move after the unit commits (NFR-504). The checks, their messages and their order are unchanged. The authorization step is unchanged and still runs before the handler (Flagged concern 2).
- **`Harmony.Infrastructure` / `Harmony.Persistence`:** implement the contract with an EF Core transaction at Read Committed over the request's `HarmonyContext`. Its first statement takes the workspace lock with the provider's lock mode (NFR-509). The repositories' own `SaveChangesAsync` calls take part in that transaction.
- **`Harmony.Api`:** no change to controllers, filters, the authorization step or startup. `HarmonyContext` has no retrying execution strategy today (read from `ServiceCollectionExtensions.AddSqlServerDatabase` and `AddPostgreDatabase` on 2026-12-08), so the code may start its own transaction. The ADR records that adding a retrying strategy later requires running this unit inside it.
- **`tests/Harmony.Infrastructure.IntegrationTests`:** the concurrency tests (NFR-501, NFR-502, NFR-504 to NFR-506, NFR-509). They run the three real handlers over the real repositories, each request with its own `HarmonyContext` and stand-ins, on both providers. The pausing interceptor and the lock-wait probe live in the test harness only; no production code exists for the tests.
- See [overview.md](../../architecture/overview.md), Cross-cutting concerns, "Board and workspace access".

### API contract

No change. The three endpoints keep their routes, required access (`board-admin` for the role change and the board removal, `workspace-creator` for the workspace removal), status codes and bodies:

- 200 with the success envelope for a stored change, as today;
- 409 (`ResultCode.Conflict`) with the last-Admin message or the board-count message for a refusal under FR-503 to FR-505, as today for the same refusal when the requests arrive one after the other;
- 200 with `Succeeded=false` and today's non-member message under FR-508, where today a competing write can end in a 500;
- a request that waits on the lock answers later than it would otherwise, by at most the time the first request holds the lock;
- 500 on a lock-wait timeout (NFR-506), as for any unexpected error today.

### Data model

No change: no new table, column or index, and no migration (answers intent Open question 2). The lock is taken on the workspace's existing row and held only for one request's transaction.

### Events and integrations

No new or changed messages. The board removal and the workspace removal publish their email after the transaction commits, as today they publish after their save. A refused request publishes nothing (FR-506, spec #27 FR-214). The role change publishes nothing, as today.

### UX notes

Not applicable: the client is unchanged. In the rare competing case, the refused Admin sees today's snackbar with today's message.

## Standards and policies applied

- **No `dotnet-instructions` standard is installed** (AGENTS.md), and no security, data-classification or UX policy skill is available in this session. The spec follows the ADRs, spec #27 and the surrounding code.
- **[ADR 2026-11-25-sql-server-and-postgresql](../../adr/2026-11-25-sql-server-and-postgresql.md):** the behaviour and its tests are the same on both providers (NFR-501). With no schema change, there is no per-provider migration (NFR-505). The lock statement is the one place that differs per provider (NFR-509).
- **[ADR 2026-11-30-board-and-workspace-membership-authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md):** rule 4's 409 for a stored-data conflict and rule 5's "rules that need stored data stay in the handlers" are kept. The lock is taken in the handlers' unit of work, not in the authorization step.
- **[Testing strategy ADR](../../adr/2026-11-26-testing-strategy.md):** Docker-based tests against real databases through Testcontainers; no skipped tests.
- **[Traceability ADR](../../adr/2026-11-26-test-traceability-tags.md):** each new test carries `[Trait("Requirement", "FR-5xx")]` or `"NFR-5xx"`. The existing FR-225, FR-234 and FR-233 tests keep their tags and do not change (NFR-503).
- **Spec #27 (FR-214):** a refused request changes nothing and publishes nothing (FR-506).
- **AGENTS.md:** the integration tests run because the data layer changes. The Api tests run because the handler behind three controller actions changes, even though no action changes.

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | The intent requires an ADR, so that later "count, then write" rules follow the same pattern. It must state the general rule (lock the owning row first), its first use (the workspace lock), the order "lock, read, check, write, commit, then cache and messages", the Read Committed requirement, the lock mode per provider (NFR-509), and what R-23's unit of work must keep. | chsakell (tech lead) | ADR written: [2026-12-08-check-then-write-rules-lock-the-owning-row](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md), `status: proposed` until the architects approve it in the pull request. R-23 may revise it (intent, Scope). |
| 2 | **The caller's own role can change under them.** The authorization step checks the caller's access before the handler takes the lock. So a waiting request goes ahead with access its caller has since lost, as long as the Admin rule still holds. For example, with three Admins, A demotes B while B's demotion of C waits, and B's request then succeeds. Had B's request arrived second, it would get 403. The intent's "exactly as if it had arrived second" therefore holds for the Admin rule (409), but not for the caller's access. FR-504's first two cases pin today's answer. Access answers are not cached, so the stale window is the lock wait only. | chsakell (product owner) | Accepted with the spec's approval (chsakell, 2026-12-08) as a follow-up: listed under "Later", "From #35", in [docs/roadmap.md](../../roadmap.md), together with concern 3. Closing it means re-checking access under the lock, which changes ADR 2026-11-30's "access is checked once, in the authorization step". |
| 3 | **Other check-then-write rules stay racy** (intent, Out of scope): "a board member must be a workspace member" (spec #27, FR-224, FR-226) while that person is removed from the workspace, including adding them to a board while they are removed. | chsakell (product owner) | Accepted with the spec's approval (chsakell, 2026-12-08) as a follow-up (intent Open question 3): listed under "Later", "From #35", in [docs/roadmap.md](../../roadmap.md), together with concern 2, and reuses the new ADR's rule. |
| 4 | **Member changes in one workspace run one at a time, and workspace edits wait for them.** A slow request holding the lock would delay others in the workspace by up to 30 seconds and then fail them (NFR-506). Today nothing slow runs inside the lock (NFR-504), but a later change could add something. | chsakell (tech lead) | Accepted, with NFR-504 as the guard: the ADR forbids calls other than the database while the lock is held. |

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| Which approach: run the check and the change together under a strict isolation level or a lock, or make the change conditional? | Answered: a workspace-row lock taken first, then read, check and write, in one Read Committed transaction (Design, "Chosen approach and why"). Decided with chsakell on 2026-12-08. A conditional write alone does not fix PostgreSQL. | chsakell |
| Does the decision need a schema change and a migration? | Answered: no (Data model, NFR-505). | spec author |
| Should the similar "workspace member" race (FR-224/FR-226 against removing someone from the workspace) be filed as its own issue now? | Carried forward to spec review, with Flagged concerns 2 and 3. Assumed meanwhile: it stays out of this feature. | chsakell |
| How long may a member change wait for the lock? | Assumed: the database command timeout (30 s), then 500 as for any unexpected error (NFR-506). No new setting. | spec author |

## Out of scope

- Boards that already have no Admin, and detecting or alerting on such boards (intent, Out of scope; roadmap "Later", "Boards without an Admin").
- The general unit of work, the transaction convention for all commands, and the outbox (R-23). This feature adds one transaction to three commands only.
- Other check-then-write rules, including the caller's own access changing while their request waits (Flagged concerns 2 and 3).
- Any change to messages, status codes, the authorization matrix or the client.
- The gRPC `AddUserCard` path, which adds a board Member and never removes an Admin.

## Rollout

- No feature flag, no migration, no configuration change: the lock takes effect when the Api is upgraded.
- With several Api instances, the lock is in the shared database, so it holds across instances. During a rolling upgrade, instances on the old version do not take the lock until they are replaced.
- Release notes: one line under fixes ("Two Admins changing members at the same moment can no longer leave a board without an Admin", #35). No upgrade step and no `harmony-docs` change (NFR-508).
