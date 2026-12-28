---
title: A rule that reads stored rows and then writes first locks one row that owns them all, in a Read Committed transaction
status: accepted         # proposed | accepted | rejected | superseded | deprecated
date: 2026-12-08
deciders: chsakell
work-item: "#35"
supersedes:
superseded-by:
---

# A rule that reads stored rows and then writes first locks one row that owns them all, in a Read Committed transaction

## Context

Since #27 a board must keep at least one Admin. Three requests can take away a board's Admin: a role change, a board removal and a workspace removal (which also removes the member's board memberships). Each handler counts the board's Admins first and writes afterwards, as separate statements that each repository saves on its own. Two requests that arrive together can both count two Admins and both go ahead, and the board is left with no Admin ([intent #35](../features/35-concurrent-member-changes/intent.md), [spec #35](../features/35-concurrent-member-changes/spec.md)).

The forces:

- **It is a write skew.** Each request changes a different row, so neither waits for the other. Read Committed, the default on both providers, does not prevent this. On SQL Server, `READ_COMMITTED_SNAPSHOT ON` (the Azure SQL default) makes reads ignore the other request's locks.
- **Both providers behave the same** ([ADR 2026-11-25-sql-server-and-postgresql](2026-11-25-sql-server-and-postgresql.md)). Self-hosters apply migrations on upgrade, so a fix without a schema change costs them nothing.
- **Rules that need stored data stay in the handlers** (rule 5 of [ADR 2026-11-30-board-and-workspace-membership-authorization](2026-11-30-board-and-workspace-membership-authorization.md)). This ADR says how such a rule is made safe against concurrent requests. It does not move the rule.
- **The losing request is refused as if it had arrived second:** the same 409 and the same message, with nothing stored or published.
- **More than one Api instance** can serve the same workspace, so an in-process lock does not hold.
- **Other rules have the same shape** (spec #35, Flagged concern 3), and R-23 will define a unit of work for all commands.

No `dotnet-instructions` standard is installed, so nothing here departs from one.

## Decision

A rule that counts or reads stored rows and then writes runs as **lock, read, check, write, commit**, in one database transaction:

1. **Lock one owning row first.** Before it reads anything the rule depends on, the request locks one existing row that owns every row the rule reads or writes. Every request under the same rule locks the same row first, and takes no other explicit lock, so these requests cannot deadlock each other.
2. **Read Committed, not snapshot.** The transaction runs at Read Committed. Each later statement then reads what was committed before it started, so a request that waited reads the stored result of the one it waited for. Snapshot, Repeatable Read and Serializable are not used for this.
3. **Lock mode per provider:** PostgreSQL `SELECT ... FOR NO KEY UPDATE`; SQL Server `SELECT ... WITH (UPDLOCK, ROWLOCK)`. Plain reads of the owning row and foreign-key checks of inserts that reference it do not wait. Writes to the owning row itself do. `FOR UPDATE` is not used on PostgreSQL, because it also blocks those foreign-key checks.
4. **Only the database inside the lock.** While the lock is held, the request calls nothing but its database. Cache eviction, broker messages and any other call happen after the commit. A refused request rolls back and publishes nothing.
5. **Waits are bounded by the command timeout.** No new setting. A request that times out, or whose transaction the database ends, fails as any unexpected error does (500), and stores and publishes nothing.
6. **The Application layer owns the boundary.** Handlers start the unit through an Application contract. Infrastructure implements it with an EF Core transaction over the request's `HarmonyContext`, and the repositories' own `SaveChangesAsync` calls take part in it. `HarmonyContext` has no retrying execution strategy today. If one is added, this unit must run inside the strategy.
7. **First use: the workspace lock.** The three member changes lock the row of the board's workspace (for a workspace removal, of that workspace). A workspace owns every board, board membership and workspace membership those requests read. So member changes in one workspace run one at a time, and a workspace edit, rename or status change waits while one runs.

## Alternatives considered

| Option | Pros | Cons | Why not chosen |
|---|---|---|---|
| **Lock the owning row, then read, check and write, at Read Committed** (chosen) | No schema change and no retry. The loser gets today's refusal from today's code path. The same behaviour on both providers. The timing can be forced in a test. | Requests in one workspace run one at a time. Writes to the workspace row wait for them. The lock statement differs per provider. | Chosen. |
| A conditional write ("delete or demote only if another Admin remains") as one statement | One statement, no transaction | On PostgreSQL at Read Committed both statements read a snapshot without the other's uncommitted write, so both still go ahead. On SQL Server it depends on the snapshot setting. It cannot cover a workspace removal, which writes several rows. | Does not fix PostgreSQL. |
| Serializable isolation | The database finds every conflict | One request is aborted (1205 on SQL Server, 40001 on PostgreSQL). Harmony would need a retry that knows provider-specific errors. The database, not the order of arrival, picks the loser. | Needs a retry and changes the refusal. |
| A version column used as a concurrency token (optimistic) | No waiting | A migration on both providers. The losing save needs a retry or a new refusal. | Schema change, and a new outcome for callers. |
| An in-process lock (as SourceControl's webhook does, #40) | Simple | Does not hold across Api instances | Not safe with more than one instance. |
| Lock each affected board's row, in Id order | Finer: requests on different boards do not wait | A workspace removal locks every board of the workspace in order, and a missed order deadlocks | More to get right, for a wait users do not notice. |

## Consequences

- **Positive:**
  - No combination of member changes leaves a board without an Admin, on either provider and with any number of Api instances.
  - Refusals, messages, status codes, the schema and the client do not change.
  - A later rule of the same shape reuses the pattern: pick the owning row, lock it first, keep everything but the database outside the lock.
- **Negative:**
  - Member changes in one workspace run one at a time. Workspace edits, renames and status changes wait for them.
  - A slow call added inside the lock would delay every member change in the workspace by up to the command timeout and then fail them. Rule 4 forbids such calls, and the #35 tests check it.
  - The lock statement is raw SQL with one form per provider.
  - The authorization step still checks the caller's access before the handler waits for the lock. A request that waits can therefore go ahead with access its caller lost in the meantime, as long as the rule still holds (spec #35, Flagged concern 2).
- **Follow-up work:**
  - R-23's unit of work and outbox must keep rule 1's order and rule 4's "publish after commit", or replace this ADR with one that supersedes it.
  - The other check-then-write races, such as "a board member must be a workspace member" while that person leaves the workspace, and re-checking the caller's access under the lock (spec #35, Flagged concerns 2 and 3), follow this ADR when they are filed.
  - Adding a retrying execution strategy to `HarmonyContext` must run this unit inside it (rule 6).
  - Spec #56 applies this ADR to the sprint lifecycle with the board row as the owning row (`IBoardLock`). Card-level writes (archive a card, move a card into or out of a sprint, create a sprint issue) do not take that lock, so one can still commit while a completion or delete runs (spec #56, Flagged concern 1). Widening the lock to them, or R-23's unit of work, follows this ADR.
