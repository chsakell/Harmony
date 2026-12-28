---
id: 56
title: Sprint lifecycle rules
artifact: spec
status: approved           # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-28            # <name>, <YYYY-MM-DD> - filled in when the sdlc:spec-approved label is added
created: 2026-12-28
intent: ./intent.md
---

# Spec: Sprint lifecycle rules

## Summary

The Harmony Api enforces the sprint lifecycle (Idle, then Active, then Completed) for every request, not only for requests from the user interface. Starting, completing, editing and the new delete action each check the sprint's status first and refuse a request the rules do not allow with a message, never a server error. Completion moves every unfinished issue to one destination, leaves archived issues where they are, records when the sprint was completed, and is saved as one database transaction under the board's lock, so it either fully happens or changes nothing. The client offers the same rules, a date range for "move to a new sprint", and a delete action for Idle sprints. The problem and its business case are in [intent.md](./intent.md).

Requirement IDs start at 601 so that their test traits do not collide with the IDs already used in the same test projects (#22 `FR-0xx` to #35 `FR-5xx`).

**Terms used in this spec**

- **Sprint statuses:** `Idle` (planned, not started), `Active` (running) and `Completed`, as stored in `SprintStatus`. The create request has no status field, so a new sprint is always Idle. "Active sprint", "Idle sprint" and "Completed sprint" always mean these sprint statuses.
- **Issue:** a card of a Scrum board that is not a child issue. Child issues are not counted, moved or unlinked by the actions in this spec; they stay attached to their parent, as today.
- **Issue statuses** (`CardStatus`): `Active` (in a sprint's list), `Backlog` (in the backlog), `Archived`, and `Deleted` (not used by these actions).
- **Backlog:** the board's issues with status `Backlog`, no sprint and no list, ordered by position. "The end of the backlog" means positions after the highest backlog position of the board.
- **Board list:** a column of the board. An **open list** is a board list that is not archived or deleted. A list's **category** is TODO, IN_PROGRESS, DONE or none (`BoardListCardStatus`).
- **Done issue:** an issue of the sprint that is in a list whose category is DONE.
- **Unfinished issue:** an issue of the sprint whose status is `Active` and that is not a done issue. This is the current meaning except that archived issues are no longer included. Which statuses count as done is R-18's subject, not this spec's.
- **Archived issue:** an issue whose status is `Archived`.
- **Destination:** where completion moves the unfinished issues: the **backlog**, an **existing sprint** (Idle or Active, of the same board, not the one being completed), or a **new sprint** that completion creates.
- **Destination list:** the list an issue lands in when it moves to a sprint: the board's open list with category TODO or IN_PROGRESS that has the lowest position.
- **Generated name:** `<board key> - Sprint <n>`, where `n` is the board's number of sprints plus one, as completion names a new sprint now.
- **Retrospective board:** a board of type Retrospective that may be linked to one sprint (`Retrospectives.SprintId`).
- **Same calendar date:** two date values with the same year, month and day; the time part is ignored, because the client edits sprint dates as days.
- **Completion time:** the moment, in UTC, at which the Api stored the sprint as Completed.
- **Board lock:** the lock on the board's row that a sprint lifecycle action takes first, following [ADR 2026-12-08](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md): lock, read, check, write, commit, in one Read Committed transaction.
- **Sprint lifecycle action:** start, complete, edit or delete of an existing sprint.
- **"409":** a failed result with `ResultCode.Conflict`, which the Api answers with HTTP 409 and the result envelope (`Succeeded=false`, `Messages`, `Code`), as spec #27 and spec #35 do. Used when the request conflicts with **stored state** (a sprint's status, its stored dates, its issues, the board's lists).
- **"Input refusal":** a failed result with no code, which the Api answers with HTTP 200 and `Succeeded=false`. Used when the request is **invalid on its own**, whatever is stored (for example two destinations, or a start date after the end date). This is the existing convention for invalid input; roadmap item R-24 will change all input refusals to 400 together.

**Order of checks.** A request that breaks several rules gets the answer of the first check it fails, in this order: (1) the authorization step (spec #27: 401, 403, 404); (2) input refusals, checked before the board lock; (3) under the board lock, 409 checks in the order of the requirement IDs (for completion: FR-601, FR-605, FR-602, FR-608). A failure that no rule names (a database error, a lock wait that exceeds the command timeout) is an unexpected error: the Api answers 500 and stores nothing, as ADR 2026-12-08 rule 5 says. The intent's "never a server error" applies to requests the rules refuse.
- **Change access:** board Admin or Member, as spec #27 defines `access=change`.

## User stories

### US1 - Completing a sprint never loses or half-moves issues (P1)

As a Scrum team member, I want completing a sprint to move every unfinished issue to the place I choose, or to do nothing at all if it fails, so that no issue disappears inside a completed sprint and no sprint is left half-completed.

- **Why this priority:** issues lost in a completed sprint and half-completed sprints are the most damaging defects in the intent; this slice alone fixes them.
- **Independent test:** complete an Active sprint with done, unfinished and archived issues to each destination and check where every issue ends up; force a failure mid-way and check that nothing changed.

### US2 - The server refuses lifecycle steps the rules do not allow (P2)

As an integrator or a team member with a stale screen, I want starting, completing and editing a sprint to be refused with a clear message when the sprint is in the wrong status or lacks dates, so that a completed sprint is never reopened and its history never changes.

- **Why this priority:** protects sprint history and reports; less frequent than completion, since the user interface already hides most wrong actions.
- **Independent test:** send start, complete and edit requests directly to the Api for sprints in each status and check the answer and the stored sprint.

### US3 - Delete a sprint created by mistake (P3)

As a Scrum team member, I want to delete an Idle sprint from the Sprints view, with its issues going back to the backlog, so that sprints created by mistake do not stay in the list forever.

- **Why this priority:** a new convenience; nothing is damaged without it.
- **Independent test:** delete an Idle sprint with issues and check that it is gone and its issues are at the end of the backlog; try to delete an Active and a Completed sprint and check the refusal.

### US4 - The board opens on a predictable sprint (P4)

As a Scrum team member on a board with several Active sprints, I want the board to open on the same sprint every time, so that I do not have to look for my sprint after every reload.

- **Why this priority:** a small usability gain that follows the owner's decision to allow several Active sprints.
- **Independent test:** create two Active sprints with different start dates and open the board without choosing a sprint.

## Functional requirements

The system named in every requirement is "the Harmony Api" unless it says "the client".

| ID | Requirement | Story |
|---|---|---|
| FR-601 | If a complete request names a sprint whose status is not Active, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-602 | If the sprint has at least one unfinished issue and the complete request names no destination, then the Harmony Api shall refuse it with 409 and change nothing. | US1 |
| FR-633 | If a complete request names more than one destination, then the Harmony Api shall refuse it with an input refusal and change nothing. | US1 |
| FR-603 | When a sprint is completed with the backlog as destination, the Harmony Api shall move every unfinished issue to the end of the board's backlog, ordered by their current position (ties by serial number), with status `Backlog`. | US1 |
| FR-604 | When a sprint is completed with an existing sprint as destination, the Harmony Api shall move every unfinished issue into that sprint, at the end of the destination list (ordered as in FR-603), with status `Active`. | US1 |
| FR-605 | If a complete request names as existing destination the sprint being completed, a Completed sprint, or a sprint that no longer exists, then the Harmony Api shall refuse it with 409 and change nothing. | US1 |
| FR-606 | If a complete request asks for a new sprint and does not give both a start date and an end date, or gives a start date later than the end date, then the Harmony Api shall refuse it with an input refusal and change nothing. | US1 |
| FR-607 | When a sprint is completed with a new sprint as destination, the Harmony Api shall create an Idle sprint on the same board with the request's start and end dates and the generated name, and move every unfinished issue into it as FR-604 does (the sprint is created also when there are none to move). | US1 |
| FR-608 | If the destination is a sprint (existing or new), the sprint has at least one unfinished issue, and the board has no open list with category TODO or IN_PROGRESS, then the Harmony Api shall refuse the completion with 409 and change nothing. | US1 |
| FR-609 | When the Harmony Api moves unfinished issues to a sprint, it shall put them in the destination list. | US1 |
| FR-610 | While completing a sprint, the Harmony Api shall leave archived issues and issues in a DONE list in the completed sprint, unchanged. | US1 |
| FR-611 | When a sprint has no unfinished issues and the complete request names no destination, the Harmony Api shall complete the sprint. When it names a destination, the Harmony Api shall check it with the same rules (FR-605, FR-606, FR-633) and, for a new sprint, create it. | US1 |
| FR-612 | When the Harmony Api completes a sprint, it shall store the status `Completed` and the completion time. | US1 |
| FR-613 | If any step of a completion fails, then the Harmony Api shall store none of its changes: the sprint, its issues and any new sprint stay exactly as they were before the request; it shall answer with the refusal of the rule that failed, or 500 for an unexpected error. | US1 |
| FR-614 | When two sprint lifecycle actions on the same board arrive together, the Harmony Api shall run them one after the other under the board lock, and check the second against the stored result of the first. | US1 |
| FR-615 | If a start request names a sprint whose status is not Idle, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-616 | If a start request names an Idle sprint that lacks a start date or an end date, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-617 | When a start request names an Idle sprint that has both dates, the Harmony Api shall set its status to Active, whether or not the board already has other Active sprints. | US2 |
| FR-618 | If an edit request changes the start date or the end date of a Completed sprint (a different calendar date, or empty where a date is stored, or a date where none is stored), then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-619 | When an edit request for a Completed sprint keeps both dates as stored, the Harmony Api shall store the new name and goal. | US2 |
| FR-620 | If an edit request gives an Active sprint a start date on a different calendar date from the stored one, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-621 | When an edit request for an Active sprint whose start date is empty gives a start date, the Harmony Api shall store it. | US2 |
| FR-622 | If an edit request for an Active sprint empties a start date or an end date that is stored, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-623 | When an edit request for an Active sprint changes only the end date (and the name or goal), and the end date is not earlier than the start date, the Harmony Api shall store it. | US2 |
| FR-634 | When an edit request names an Idle sprint, the Harmony Api shall keep the current rules: both dates are optional and may be cleared, and a start date later than the end date is an input refusal. | US2 |
| FR-624 | The Harmony Api shall provide `DELETE api/Sprints/{id}`, with change access on the sprint's board. | US3 |
| FR-625 | If a delete request names a sprint whose status is not Idle, then the Harmony Api shall refuse it with 409 and change nothing. | US3 |
| FR-626 | When an Idle sprint is deleted, the Harmony Api shall move its issues that are not archived to the end of the board's backlog with status `Backlog` (ordered as in FR-603), remove the sprint link from its archived issues (they stay archived) and from its retrospective, and then delete the sprint, in one transaction under the board lock. | US3 |
| FR-627 | When a Scrum board is opened without a chosen sprint, the Harmony Api shall select the first Active sprint in this order, and return the board's Active sprints in the same order: earliest start date first, empty start dates last, then by name (ordinal, case-insensitive), then by Id. | US4 |
| FR-628 | The client shall offer start for Idle sprints, complete for Active sprints, and delete for Idle sprints only, and show the Harmony Api's message when it refuses an action. | US2, US3 |
| FR-629 | When the user chooses "move to a new sprint" in the complete dialog, the client shall ask for the new sprint's start and end dates, pre-filled with today and today plus the completing sprint's length in days (its end date minus its start date; 14 when either is empty), and not send the request until both are given and the start is not later than the end. | US1 |
| FR-635 | While the sprint has at least one unfinished issue, the client's complete dialog shall keep the Complete button disabled until exactly one destination is chosen. | US1 |
| FR-630 | While editing a Completed sprint, the client shall not let the user change its dates; while editing an Active sprint that has a start date, the client shall not let the user change the start date. | US2 |
| FR-631 | When the user deletes a sprint, the client shall ask for confirmation, stating how many issues will move to the backlog. | US3 |
| FR-632 | The Harmony Api's sprint responses (`SprintDto`, `SprintSummary`) shall include the completion time, empty for sprints that are not Completed and for sprints completed before this change. | US1 |

### Acceptance scenarios

- **FR-601** - Given an Idle sprint, when a complete request with the backlog as destination arrives, then the answer is 409 with a message that only an Active sprint can be completed, and the sprint stays Idle with its issues. The same for a Completed sprint.
- **FR-602** - Given an Active sprint with two unfinished issues, when a complete request names no destination, then the answer is 409 saying a destination is required for its unfinished issues, and the sprint stays Active with both issues. The old request body with no destination is refused the same way.
- **FR-633** - Given an Active sprint, when a request sets both "move to backlog" and an existing sprint, then the answer is an input refusal saying only one destination may be chosen, whether or not the sprint has unfinished issues, and nothing changes.
- **FR-603** - Given a backlog with issues at positions 0 to 2 and an Active sprint with unfinished issues A (TODO list, position 1) and B (IN_PROGRESS list, position 0), when the sprint is completed to the backlog, then B is at backlog position 3 and A at 4, both with status `Backlog`, no sprint and no list.
- **FR-604** - Given an Active sprint with unfinished issue A and an Idle sprint S2 whose TODO list already holds two issues, when the sprint is completed to S2, then A belongs to S2, is in the TODO list after the two existing issues, and has status `Active`. The same holds when S2 is another Active sprint.
- **FR-605** - Given an Active sprint S1, when a complete request names S1 itself, or a Completed sprint of the same board, as destination, then the answer is 409 and nothing changes. A destination sprint of another board, or one that does not exist when the request arrives, is refused by the authorization step, as today (spec #27): every board item a request names must be on the owning board, whatever access the caller has elsewhere. A destination deleted while the request waited for the board lock is refused with 409, the only case in which FR-605's "no longer exists" applies.
- **FR-606** - Given an Active sprint with unfinished issues, when a complete request asks for a new sprint with no end date, or with a start date after the end date, then the answer is an input refusal, no sprint is created and the sprint stays Active. Equal start and end dates, and start dates in the past, are accepted (as the existing create and edit rule accepts them).
- **FR-607** - Given board key `HRM` with three sprints and an Active sprint with unfinished issue A, when the sprint is completed to a new sprint from 2027-01-04 to 2027-01-15, then a fourth sprint `HRM - Sprint 4` exists, Idle, with those dates, and A is in it.
- **FR-608** - Given a board whose active lists all have category DONE or no category, when a sprint is completed to an existing sprint, then the answer is 409 saying the board has no TODO or IN_PROGRESS list, and nothing changes.
- **FR-609** - Given a board with lists `In progress` (IN_PROGRESS, position 1) and `To do` (TODO, position 0), loaded in either order, when a sprint is completed to another sprint, then the unfinished issues land in `To do`.
- **FR-610** - Given an Active sprint with an archived issue, an issue in a DONE list and an unfinished issue, when it is completed to the backlog, then the archived issue is still archived and still in the completed sprint, the done issue is still in the completed sprint, and only the unfinished issue moved.
- **FR-611** - Given an Active sprint whose issues are all done or archived, when a complete request names no destination, then the sprint is Completed and no issue moved. Given the same sprint, when the request asks for a new sprint from 2027-01-04 to 2027-01-15, then the sprint is Completed and an empty Idle sprint with those dates exists, even on a board with no TODO or IN_PROGRESS list.
- **FR-612** - Given an Active sprint, when it is completed, then the stored status is `Completed` and the completion time is in UTC, not earlier than the UTC time read just before the request was sent and not later than the time read just after the answer arrived.
- **FR-613** - Given an Active sprint with unfinished issues, when the completion to a new sprint fails after the new sprint was created and some issues were moved (failure forced in the test), then the new sprint does not exist, every issue has its old sprint, list, position and status, and the sprint is Active with no completion time. Verified on SQL Server and PostgreSQL. When the failure is the new sprint's creation being refused, the answer is that refusal's message, not a server error.
- **FR-614** - Given an Active sprint, when two complete requests for it arrive together, then exactly one succeeds and the other is answered 409 (the sprint is no longer Active). Given an Idle sprint S2, when a delete of S2 and a completion to S2 arrive together, then either the completion runs first and the delete, which still finds S2 Idle, moves the newly arrived issues to the backlog and deletes S2; or the delete runs first and the completion is refused with 409 because S2 no longer exists. In neither order is an issue left pointing at a deleted sprint, and no request is answered 5xx.
- **FR-615** - Given a Completed sprint, when a start request arrives, then the answer is 409 saying only an Idle sprint can start, and the sprint stays Completed. The same for an Active sprint.
- **FR-616** - Given an Idle sprint with a start date and no end date, when a start request arrives, then the answer is 409 saying the sprint needs start and end dates, and it stays Idle.
- **FR-617** - Given a board with one Active sprint and an Idle sprint with both dates, when the Idle sprint is started, then both sprints are Active.
- **FR-618** - Given a Completed sprint from 2026-12-01 to 2026-12-14, when an edit request sets the end date to 2026-12-20, then the answer is 409 saying a completed sprint's dates cannot change, and the stored dates are unchanged.
- **FR-619** - Given the same Completed sprint, when an edit request renames it and sends both stored dates, then the new name is stored and the dates are unchanged. A Completed sprint created without dates may be renamed with both dates empty.
- **FR-620** - Given an Active sprint that started on 2026-12-01, when an edit request sets the start date to 2026-12-03, then the answer is 409 saying a running sprint's start date cannot change.
- **FR-621** - Given an Active sprint with no start date (created under the old rules), when an edit request gives a start date and an end date, then both are stored.
- **FR-622** - Given an Active sprint with both dates, when an edit request sends an empty end date, then the answer is 409 saying a running sprint keeps its dates, and the stored end date is unchanged. Given an Active sprint created without dates under the old rules, when an edit request renames it with both dates empty, then the new name is stored.
- **FR-623** - Given an Active sprint from 2026-12-01 to 2026-12-14, when an edit request sets the end date to 2026-12-18, then it is stored. When it sets the end date to 2026-11-30, then the existing input refusal ("Due date must be greater than start date") is returned. An end date equal to the start date is stored; the existing message's wording is kept, although equal dates were always accepted.
- **FR-634** - Given an Idle sprint from 2026-12-01 to 2026-12-14, when an edit request clears both dates, then the sprint is stored with no dates; when it sets the start after the end, then the existing input refusal is returned.
- **FR-624** - Given the authorization matrix, when the Api tests run, then `api/Sprints/{id:guid}` `DELETE` has a `resource` line with `access=change; id=sprint`, and an Observer, a non-member and an anonymous caller are refused as for the other sprint actions.
- **FR-625** - Given an Active sprint and a Completed sprint, when a delete request names either, then the answer is 409 saying only an Idle sprint can be deleted, and the sprint and its issues are unchanged.
- **FR-626** - Given an Idle sprint with issues A (TODO list), B (DONE list), archived issue C and a linked retrospective, when it is deleted, then the sprint no longer exists, A and B are at the end of the backlog with status `Backlog`, C is archived with no sprint, and the retrospective board still exists with no sprint link.
- **FR-627** - Given Active sprints "Beta" (starts 2026-12-10), "Alpha" (starts 2026-12-01) and "Legacy" (no start date), when the board is opened without a sprint, then "Alpha" is selected and the Active sprints are returned as Alpha, Beta, Legacy. Two sprints with the same start date and the names "beta" and "Alpha" are returned as Alpha, beta.
- **FR-628** - Given the Sprints view, then the Start action appears only on Idle sprints, Complete only on Active sprints and Delete only on Idle sprints; given a stale view where another user already completed the sprint, when the user clicks Complete, then the Api's 409 message is shown and the list reloads.
- **FR-629** - Given the complete dialog of a sprint from 2026-12-01 to 2026-12-15, opened on 2026-12-28, when the user picks "new sprint", then start and end date fields appear with 2026-12-28 and 2027-01-11, and the Complete button is disabled while either is empty or the start is after the end.
- **FR-635** - Given the complete dialog of a sprint with unfinished issues, then the Complete button is disabled until a destination is chosen; for a sprint with no unfinished issues, it is enabled with no destination chosen. The dialog learns which issues are unfinished from the existing pending-issues endpoint (`GET api/Board/{id}/sprints/{sprintId}/cards/pending`), which applies the same definition.
- **FR-630** - Given the edit dialog of a Completed sprint, then both date fields are read-only; for an Active sprint with a start date, the start date field is read-only and the end date field is editable.
- **FR-631** - Given an Idle sprint with 5 issues that are not archived, when the user clicks Delete, then a confirmation says the 5 issues will move to the backlog, and nothing is sent until the user confirms.
- **FR-632** - Given a sprint completed after this change and one completed before it, when the board's sprints are listed, then the first has its completion time and the second has an empty completion time.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-601 | Data / compatibility | The schema change is one EF Core migration per provider (SQL Server and PostgreSQL) that adds one nullable column and applies on startup with no manual step. Existing sprints keep all their values; existing Completed sprints get an empty completion time. Proven by the integration tests on both providers. |
| NFR-602 | Reliability | No request that a rule in this spec refuses is answered with a 5xx status. Every refusal named by FR-601 to FR-635 has a test that asserts its result code (`Conflict` or none) and message at the handler level, and the Api integration tests assert the HTTP status (409 or 200 with `Succeeded=false`) for one refusal of each action (start, complete, edit, delete). |
| NFR-603 | Consistency | Every sprint lifecycle action runs as one transaction under the board lock (ADR 2026-12-08 rules 1 to 6). While the lock is held, the action calls only its database: no cache, broker, SignalR or HTTP call (ADR rule 4). |
| NFR-604 | Concurrency | A lifecycle action that waits for the board lock waits at most the database command timeout (default 30 s, ADR rule 5) and then fails as an unexpected error (500), storing nothing. This is the only 5xx the rules allow, and it is not a refusal (see Order of checks). |
| NFR-605 | Performance | Completing a sprint with 500 unfinished issues stores its changes in under 5 seconds, measured inside the handler from acquiring the board lock to commit (lock wait excluded), in the integration tests on both providers. The test fails above 10 seconds to stay stable on shared CI runners and logs the measured time. |
| NFR-606 | Security | The new delete endpoint uses the existing authorization step with `access=change` on the sprint's board (spec #27); the authorization matrix has its line, and no existing matrix line changes. |
| NFR-607 | Traceability | Each R-17 `_KnownIssue` test in `CompleteSprintCommandHandlerCharacterizationTests` is changed to prove the new rule, loses the `_KnownIssue` suffix, and carries the `Requirement` trait of that rule (see the mapping under Rollout). |
| NFR-608 | Localization | Every new refusal message goes through `IStringLocalizer`, as the existing sprint messages do. |

## Design

### Components affected

See [docs/architecture/overview.md](../../architecture/overview.md).

- **Harmony.Domain:** `Sprint` gains the completion time.
- **Harmony.Application:** the start, complete and create/edit sprint handlers gain the status and date rules; a new delete sprint command; the complete command gains the new sprint's dates. Completion stops dispatching the move-to-backlog, move-to-sprint and create-sprint commands as separate saves and runs all its writes in one board-locked transaction. A board lock contract sits next to the existing `IWorkspaceLock` (same shape, different owning row). The board query orders Active sprints.
- **Harmony.Infrastructure / Persistence:** the board lock implementation (same lock statements as `WorkspaceLock`, on the `Boards` row); the pending-issues query excludes archived issues and orders the destination list by position; sprint deletion; the `Sprints` column and the two migrations.
- **Harmony.Api:** `SprintsController` gains `DELETE {id}`; the authorization matrix gains its line.
- **Harmony.Client:** Sprints and Sprint views (actions per status, delete with confirmation), the complete dialog (destination required, new-sprint dates) and the sprint edit dialog (read-only dates).
- **harmony-docs:** `guide/scrum/sprints.md`.

No other service reads sprints: Automations, Notifications, SignalR and SourceControl reference no sprint data (checked 2026-12-28), so no event changes.

### API contract

All routes are under the gateway's `/core` prefix. Status codes for authorization (401, 403, 404 for what the caller cannot see or what does not exist) are unchanged from spec #27.

| Endpoint | Change | Success | Refusals |
|---|---|---|---|
| `PUT api/Sprints/{id}/start` | Status and date rules (FR-615 to FR-617). Body unchanged. | 200, `Succeeded=true`, "Sprint has started" | 409 not Idle; 409 missing dates |
| `POST api/Sprints/{id}/complete` | Body gains `NewSprintStartDate` and `NewSprintEndDate` (nullable dates, required when `CreateNewSprint` is true). Existing fields unchanged: `CreateNewSprint`, `MoveToBacklog`, `MoveToSprintId`. | 200, `Succeeded=true`, "Sprint has been completed" | 409 not Active (FR-601); 409 invalid existing destination (FR-605); 409 unfinished issues and no destination (FR-602); 409 no TODO/IN_PROGRESS list (FR-608); input refusal for several destinations (FR-633) or missing/invalid new-sprint dates (FR-606). `MoveToSprintId` counts as a destination when it is not null and not `Guid.Empty`; new-sprint dates sent with `CreateNewSprint=false` are ignored. |
| `POST api/Board/{id}/sprints` (create and edit) | Edit rules per status (FR-618 to FR-623). Create unchanged. Body unchanged. | 200 with the `SprintDto` | 409 Completed dates changed (FR-618); 409 Active start date changed (FR-620) or stored date emptied (FR-622); input refusal for start after end (existing) |
| `DELETE api/Sprints/{id}` | New. No body. `access=change; id=sprint`. | 200, `Succeeded=true`, "Sprint has been deleted" | 409 not Idle |
| `GET` sprint endpoints returning `SprintDto` or `SprintSummary` | Responses gain `DateCompleted` (nullable, UTC). | | |
| `GET api/Board/{id}` | `ActiveSprints` ordered per FR-627; `SelectedSprint` follows it when no sprint is requested. | | |

"Exactly one destination" counts `MoveToBacklog=true`, `CreateNewSprint=true` and a non-null `MoveToSprintId` as one choice each. Clients that send the old complete body still work for the backlog and existing-sprint destinations; "new sprint" without dates is now refused (see Rollout).

### Data model

- `Sprints.DateCompleted`: nullable date-time, the completion time in UTC. Same column type as `StartDate` and `EndDate` on each provider (`datetime2` on SQL Server, `timestamp without time zone` on PostgreSQL, which runs with Npgsql's legacy timestamp behaviour). The value is UTC by convention; the name matches `Cards.DateCompleted`, which R-18 moves to UTC as well.
- Existing rows: empty (owner's decision, 2026-12-28). No backfill.
- Deleting a sprint deletes its row. Before that, in the same transaction, its issues are moved or unlinked and its retrospective is unlinked (FR-626), so the existing foreign keys from `Cards.SprintId` and `Retrospectives.SprintId` never block the delete. No foreign-key or cascade rule changes.

### Events and integrations

None. Sprint actions publish no broker messages today, and this spec adds none. Card moves during completion and delete publish nothing today either (the move commands have no side effects beyond the database, checked 2026-12-28), so keeping them inside the lock satisfies ADR rule 4.

### UX notes

- **Sprints view (the board's list of sprints) and Sprint view (one sprint's page):** both already offer Start and Complete, so both get the same rules. Start on Idle sprints, Complete on Active sprints, Edit on all, Delete on Idle sprints (menu item, error colour). A refused action shows the Api's message in the existing snackbar and reloads the list.
- **Complete dialog:** the three destinations stay as they are now. The Complete button is disabled until a destination is chosen when the sprint has unfinished issues. The "new sprint" choice shows a start and an end date picker (FR-629). The existing-sprint list keeps offering Idle and Active sprints of the board other than this one.
- **Edit dialog:** date pickers read-only per FR-630, with a helper text ("A completed sprint keeps its dates" / "A running sprint keeps its start date").
- **Delete confirmation:** "Delete <name>? Its <n> issues will move to the backlog." Buttons: Delete (error colour), Cancel.
- **Board:** the sprint selector lists Active sprints in the FR-627 order.
- New texts go through the client's localizer, as the existing sprint texts do.

## Standards and policies applied

- **No `dotnet-instructions` standard is installed** (AGENTS.md, Standards). The spec follows the surrounding code's conventions: the result envelope, `IStringLocalizer` messages, Mediator commands with `IResourceRequest` declarations.
- **[ADR 2026-12-08 check-then-write rules lock the owning row](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md):** every sprint lifecycle action locks the board row first, then reads, checks and writes in one Read Committed transaction, with nothing but the database inside the lock (FR-613, FR-614, FR-626, NFR-603, NFR-604). The board row owns every row these actions read or write: the sprints, their issues and the board's lists. This is the "later rule of the same shape" the ADR's consequences anticipate, so no new ADR is needed.
- **[ADR 2026-11-30 board and workspace membership authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) and spec #27:** the new endpoint declares the sprint as its primary resource and needs change access; lifecycle rules stay in the handlers (ADR rule 5); refusals reuse 409 with `ResultCode.Conflict` for a conflict with stored state.
- **[ADR 2026-11-25 SQL Server and PostgreSQL](../../adr/2026-11-25-sql-server-and-postgresql.md):** one migration per provider; tests on both (NFR-601, FR-613).
- **Roadmap R-24 (validation and error contract):** input errors keep the existing 200 `Succeeded=false` answer instead of introducing 400 for sprints alone; R-24 changes them all together.
- **AGENTS.md test rules:** `[Trait("Requirement", "FR-6xx")]` on every test; a new controller action needs its authorization-matrix line; the R-17 `_KnownIssue` tests change on purpose (NFR-607).
- **Policy skills:** none available in this session apply (no security, data classification, UX or brand skill installed).

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | Card-level actions (archive a card, move a card into or out of a sprint, create a sprint issue) do not take the board lock. One that commits while a completion or delete is running can still race with it: for example, an issue archived during a completion may already have moved, or an issue added to a sprint being deleted makes the delete fail its foreign-key check and answer 500 (an unexpected error, not a refusal, so it does not break NFR-602; nothing is stored). The window is the duration of one lifecycle action. Locking every card write on the board row would serialize all card edits on a board. | chsakell (tech lead) | Open. Recommendation: accept for this item and record it under the ADR's follow-up work; R-23's unit of work can widen the lock. |
| 2 | "Move to a new sprint" without dates is now refused. An integrator or an older client that relied on it gets an input refusal instead of a sprint without dates. Harmony has no versioned API and no known external integrators. | chsakell (product owner) | Open. Recommendation: accept; mention it in the release notes. |
| 3 | The generated name `<board key> - Sprint <n>` counts the board's sprints. After a delete, the count drops and a new sprint can repeat an existing name. Sprint names are not unique today, so nothing breaks, but two sprints may look alike. | chsakell (product owner) | Open. Recommendation: accept; the user can rename the sprint. |
| 4 | Completion stops reusing the move-to-backlog, move-to-sprint and create-sprint commands as separate requests (each saves on its own), so their logic is shared in a way that works inside one transaction. This touches code paths the Backlog and Sprint views also use. | chsakell (tech lead) | Open. The plan must keep those views' behaviour and prove it with their existing tests. |

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| Which Active sprint does the board show when there are several? | Assumed: the one with the earliest start date, empty start dates last, then by name (FR-627). The board already has a selector; only the default was arbitrary (`GetBoardHandler.cs`, `activeSprints[0]` of an unordered query). Owner to confirm in review. | chsakell |
| What happens to the issues of a deleted Idle sprint? | They move to the end of the backlog; archived issues stay archived and lose the sprint link (owner, 2026-12-28; FR-626). | chsakell |
| Which completion time do existing completed sprints get? | None: it stays empty, because it was never recorded (owner, 2026-12-28). R-19 falls back to the planned end date when it is empty. | chsakell |
| Can the dates of an Active sprint still change? | Only the end date; the start date is fixed once set, and a legacy Active sprint without a start date may set it once (owner, 2026-12-28; FR-620 to FR-623). | chsakell |
| Does "move to a new sprint" take its dates from the request? | Yes (FR-606, FR-607, FR-629). The intent requires the new sprint to have dates; the request is the only place they can come from without guessing. | spec |
| Which sprints are valid existing destinations: Idle only, as the intent words it, or Idle and Active? | Idle or Active sprints of the same board, other than the one completing (owner, 2026-12-28). Keeps the existing dialog and fits the decision that a board may have several Active sprints. | chsakell |
| What happens to a retrospective linked to a deleted Idle sprint? | Assumed: the retrospective board stays and loses its sprint link (FR-626). Deleting it would lose its entries; refusing would block the "created by mistake" case. | chsakell |

## Out of scope

- Which statuses count as done, and card completion dates (R-18). Completion keeps the existing DONE-list meaning.
- Burndown and other report fixes (R-19); they will read `DateCompleted`.
- Rules for adding or removing issues outside completion and delete (see Flagged concern 1).
- A general unit of work for every command (R-23).
- 400 answers with ProblemDetails for invalid input (R-24).
- Showing the completion time in the client.
- Reopening a completed sprint, or moving an Active sprint back to Idle.

## Rollout

- **Migration order:** the two migrations ship with the Api and apply at startup, as all Harmony migrations do. The column is nullable, so the new Api runs on the old data and an older Api ignores the column during a rolling update.
- **Backward compatibility:** the complete request body gains two optional fields. Old clients keep working for the backlog and existing-sprint destinations; "new sprint" now needs dates (Flagged concern 2), and a body with no destination is refused while the sprint has unfinished issues (FR-602). Responses gain one nullable field.
- **What users notice:** the intent says teams keep working the same way. In the user interface two things now require input that was optional: a destination when the sprint has unfinished issues, and dates for a new sprint. Both are needed to meet the intent's outcomes; the user guide explains them.
- **Backfill:** none (Open questions).
- **No feature flag:** the rules fix defects; there is no reason to run without them.
- **Known-issue tests (NFR-607):**
  - `Handle_IdleSprint_CompletesIt_KnownIssue` proves FR-601.
  - `Handle_NoOptionChosen_CompletesTheSprintWithItsPendingCardsInside_KnownIssue` proves FR-602.
  - `Handle_CreateNewSprintFails_ThrowsNullReferenceException_KnownIssue` proves FR-613 (a failed step answers with a message and stores nothing).
  - `Handle_CreateNewSprint_CreatesItWithoutDates_KnownIssue` proves FR-606 and FR-607.
  - `Handle_MoveToSprint_TakesTheFirstOpenListInLoadOrder_KnownIssue` proves FR-609.
  - The roadmap's known-issue list and the overview's known issues drop the R-17 entries in the same pull request.
- **Communication:** update `harmony-docs/guide/scrum/sprints.md` in the same release (a pull request in the harmony-docs repository, linked from this feature's pull request; checked at review) (start needs dates; completion destinations and new-sprint dates; archived issues stay; completed sprints keep their dates; Active sprints keep their start date; delete an Idle sprint; which Active sprint the board opens on). Release notes mention Flagged concern 2.
