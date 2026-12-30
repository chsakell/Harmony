---
id: 62
title: Every list has a status category, and completion dates are reliable
artifact: spec
status: draft              # draft | approved | superseded
owner: chsakell
approved-by:               # <name>, <YYYY-MM-DD> - filled in when the sdlc:spec-approved label is added
created: 2026-12-30
intent: ./intent.md
---

# Spec: Every list has a status category, and completion dates are reliable

## Summary

Every list of a Kanban or Scrum board belongs to one status category (To Do, In Progress or Done), which a team chooses when it creates the list and can change later; a board always keeps at least one open Done list. One rule decides an issue's completion date and the "card completed" email, whichever request moves the issue: the date is set in UTC when the issue enters Done, cleared when it leaves, and kept while it moves inside Done; the email is sent once each time the issue enters Done. Existing lists without a category become To Do on upgrade, on both database providers, and stored completion dates are not rewritten. The views away from the board show an issue's status in its category's colour. The problem and its business case are in [intent.md](./intent.md).

Requirement IDs start at 701 so that their test traits do not collide with the IDs already used in the same test projects (#22 `FR-0xx` to #56 `FR-6xx`).

**Terms used in this spec**

- **Category:** the status category of a board list, stored today as the list's `CardStatus` (`BoardListCardStatus`): `TODO` (0, shown as "To Do"), `IN_PROGRESS` (1, "In Progress") or `DONE` (2, "Done"). Before this change it may also be empty (null). The Api's field keeps the name `cardStatus`; this spec and the user interface say "category".
- **Status words:** "list status" is a list's `BoardListStatus` (Active, Archived, Deleted), changed by the **list status request** (`PUT api/Lists/{id}/status`). "Issue status" is a card's `CardStatus` (Active, Backlog, Archived, Deleted). Where the user interface shows an issue's "Status", it shows the issue's list.
- **Done list:** a board list whose category is `DONE`. An **open list** is a list that is not archived or deleted (`BoardListStatus.Active`). An **open Done list** is both.
- **Issue:** any card of a Kanban or Scrum board, child issues included. Child issues sit in lists and follow the same rules.
- **In Done:** an issue is in Done when its list is a Done list, whatever the list's or the issue's status (`CardStatus` of the card: Active, Backlog, Archived). An issue without a list (the backlog) is not in Done.
- **Enters Done:** a placement action that changes an issue from not in Done (a list that is not a Done list, or no list) to in Done, including creating an issue directly in a Done list. **Ends outside Done:** a placement action after which the issue is not in Done (it left Done, or it was not in Done before either). **Moves inside Done:** a placement action after which the issue is in Done and was in Done before (a reorder in one Done list, a move between two Done lists, or reactivating an issue into the Done list it was archived in).
- **Completion date:** the issue's `DateCompleted`.
- **Completed email:** the "card completed" email notification the Api publishes for the Harmony Notifications service (`CardCompletedNotification`), which emails the issue's members who opted in.
- **Placement action:** every request that sets or changes an issue's list or position in a list, or takes it out of a list: move card (with or without a position, a child issue included), the gRPC move that Harmony Automations calls, move to sprint, create sprint issue (which adds an issue to a sprint), create card, create child issue, reactivate cards, move to backlog, and sprint completion (to the backlog or to a sprint) and sprint delete (spec #56). A bulk action is one placement action per issue it places.
- **Retrospective board:** a board of type `Retrospective`. Its lists have no category a team can see or choose; they keep the stored `TODO` they get today.
- **Board lock:** the lock on the board's row ([ADR 2026-12-08](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md), `IBoardLock` from spec #56): lock, read, check, write, commit, in one Read Committed transaction.
- **Change access:** board Admin or Member, as spec #27 defines `access=change`. Observers and public readers do not have it.
- **"409":** a failed result with `ResultCode.Conflict`, answered with HTTP 409 and the result envelope (`Succeeded=false`, `Messages`, `Code`), as specs #27, #35 and #56 use it, for a request that conflicts with stored state.
- **"Input refusal":** a failed result with no code, answered with HTTP 200 and `Succeeded=false`, for a request that is invalid on its own (the existing convention until R-24).
- **Now:** the Api's current time in UTC, read from the registered `TimeProvider`, so tests can fix it.

**Order of checks.** A request that breaks several rules gets the answer of the first check it fails: (1) the authorization step (spec #27: 401, 403, 404); (2) input refusals; (3) 409 checks in the order of the requirement IDs. The 409 checks of change category (FR-716, FR-717) and of the list status request (FR-718) run under the board lock. A failure no rule names (a database error, a lock wait beyond the command timeout) is an unexpected error: 500, nothing stored, nothing published.

## User stories

### US1 - Completion dates and the completed email are right for every move (P1)

As a product owner reading sprint reports, and as an issue member, I want an issue's completion date to be the UTC moment it entered Done, and one completed email for that moment, whoever or whatever moved it, so that reports and inboxes can be trusted.

- **Why this priority:** wrong dates make every report wrong and repeated emails annoy every member; it fixes the default Done list for every team today, without needing new lists.
- **Independent test:** move issues into, inside, between and out of Done lists through each placement action, including the gRPC move an automation uses, and check the stored date and the published emails.

### US2 - Teams give every list a category (P2)

As a board Admin or Member who shapes the workflow, I want to choose a list's category when I create it and to change it later, so that "Released" or "Closed" can count as done.

- **Why this priority:** lets teams leave the default Done list; depends on US1 only for the dates of the new Done lists to be right.
- **Independent test:** create a list with category Done, move an issue into it, complete the sprint and check the issue counted as done; try to remove the board's last Done list and check it is refused; upgrade a database with uncategorized lists on both providers.

### US3 - The category shows wherever an issue's status shows (P3)

As a team member looking at a sprint, the work items or an issue, I want its status coloured by category, grey for To Do, blue for In Progress and green for Done, so that I see at a glance what is finished without knowing every list's name.

- **Why this priority:** presentation only; the data is already in the responses.
- **Independent test:** open the sprint view, work items, the issue view and its child issues for issues in lists of each category and check the colour and the text.

## Functional requirements

| ID | Requirement | Story |
|---|---|---|
| FR-701 | When a placement action makes an issue enter Done, the Harmony Api shall set its completion date to now (UTC). | US1 |
| FR-702 | When a placement action ends with an issue outside Done, the Harmony Api shall leave its completion date empty. | US1 |
| FR-703 | When a placement action moves an issue inside Done, the Harmony Api shall keep its completion date unchanged, an empty one included. | US1 |
| FR-704 | When a placement action makes an issue enter Done, the Harmony Api shall publish one completed email for that issue, after the change is stored. | US1 |
| FR-705 | When a placement action moves an issue inside Done or ends with it outside Done, the Harmony Api shall publish no completed email for it. | US1 |
| FR-706 | When the gRPC move that Harmony Automations calls places an issue in a list, the Harmony Api shall apply FR-701 to FR-705 as for a move by a person. | US1 |
| FR-707 | If a placement action fails or is refused (by authorization, input checks or the sprint rules of spec #56) for an issue, then the Harmony Api shall store no completion date change and publish no completed email for that issue. | US1 |
| FR-711 | When a user with change access creates a list, the Harmony Api shall store the category the request names, or `TODO` when it names none. | US2 |
| FR-712 | If a create list request names a category and the board is a Retrospective board, then the Harmony Api shall refuse it with 409 and create nothing. | US2 |
| FR-713 | If a create list request names a category value other than `TODO`, `IN_PROGRESS` or `DONE`, or a change category request names no value or another value, then the Harmony Api shall answer with an input refusal and change nothing. | US2 |
| FR-714 | When a user with change access changes the category of a list (open or archived) of a Kanban or Scrum board to a different category, the Harmony Api shall store it and return it in later board loads, board lists queries, load list queries and issue views. | US2 |
| FR-715 | When a list's category changes, the Harmony Api shall change no issue's completion date and publish no completed email. | US2 |
| FR-716 | If a change category request names a list of a Retrospective board, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-717 | If a change category request would change the board's only open Done list to another category, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-718 | If a list status request would archive or delete the board's only open Done list, then the Harmony Api shall refuse it with 409 and change nothing. | US2 |
| FR-719 | When a change category request names the category the list already has, the Harmony Api shall answer success, store nothing and publish nothing. | US2 |
| FR-720 | When a list's category change is stored, the Harmony Api shall publish a list category changed message for the board's live viewers, after the commit. | US2 |
| FR-721 | When the database is upgraded, the Harmony database migration shall set every list without a category to `TODO`, keep every other list's category, and change no completion date. | US2 |
| FR-722 | When a sprint is completed, the Harmony Api shall treat an issue in any open or archived Done list, a team-added one included, as done and leave it in its list. | US2 |
| FR-723 | When a sprint's burndown is read, the Harmony Api shall subtract the story points of each sprint issue with a completion date on the calendar date of that completion date as stored, whichever Done list it entered. | US2 |
| FR-724 | When the Harmony Notifications service sends a completed email for an issue in a team-added Done list, it shall send it to the issue's members who opted in, as for the default Done list. | US2 |
| FR-731 | When a user with change access creates a list on a Kanban or Scrum board, the Harmony client shall offer the category, preselected `To Do`, and send the chosen one. | US2 |
| FR-732 | While a Kanban or Scrum board is shown, the Harmony client shall show each list's category in its header as text and colour, and offer users with change access an action to change it. | US2 |
| FR-733 | While a list is the board's only open Done list, the Harmony client shall disable its archive action and its change to another category; for users with change access it shall enable them on every other list. | US2 |
| FR-734 | While a Retrospective board is shown, the Harmony client shall show no category and offer no category choice. | US2 |
| FR-741 | When the sprint view, the work items, the issue view's status or the child issues table shows an issue's list, the Harmony client shall show the list title with its category's colour and icon, and the category name as its tooltip and accessible name: grey and an empty circle (To Do), blue and a half-filled circle (In Progress), green and a check (Done). | US3 |

### Acceptance scenarios

- **FR-701**
  - Given an issue in To Do and now fixed at 2026-12-30 10:00 UTC, when it is moved into Done, then its completion date is 2026-12-30 10:00 with `DateTimeKind.Utc`. (Changes `Handle_IntoDoneList_DateCompletedIsServerLocalTime_KnownIssue`.)
  - Given a child issue in To Do, when it is moved into Done without a position (the child issues table), then its completion date is now. (Changes `Handle_ChildIssueWithoutPositionIntoDone_SetsNoDateCompleted_KnownIssue`.)
  - One scenario per other placement action that can place an issue in a Done list: move to sprint into a Done list, create sprint issue in a Done list, create card in a Done list, create child issue in a Done list, reactivate into a Done list an issue that was archived in a To Do list (the reactivate request names the target list). Each ends with completion date now.
  - Given an issue archived while in a Done list with completion date D, when it is reactivated into a Done list, then it moves inside Done and keeps D (FR-703).
- **FR-702**
  - Given an issue in Done with a completion date, when it is moved to In Progress, then its completion date is empty.
  - Given an issue in Done with a completion date, when it is moved to the backlog (move to backlog) or its Idle sprint is deleted, then its completion date is empty.
  - Given an issue dated D whose Done list was changed to `TODO` (FR-715), when it is moved to In Progress, then its completion date is empty.
- **FR-703**
  - Given an issue in Done with completion date D, when it is moved to another position in the same list, then its completion date is still D. (Changes `Handle_ReorderInsideDone_ResetsDateCompletedAndResendsTheEmail_KnownIssue`.)
  - Given an issue in Done list "Done" with completion date D and an open Done list "Released", when it is moved to "Released", then its completion date is still D.
  - Given an issue in Done with no completion date (recorded before the upgrade), when it is reordered inside Done, then it still has none.
- **FR-704** - Given an issue in To Do, when it is moved into Done, then exactly one completed email is published for it, and only after the move is stored. Given the same issue then moved out and back in, then a second email is published for the second entry. ("Published" is what the Api guarantees. The Notifications service still collapses repeats for one issue within 10 seconds and checks the issue is done when it sends, so a quick out-and-back-in sends one email and a quick in-then-out sends none. This is intended: the email reports the issue's state when it is sent.)
- **FR-705** - Given an issue in Done, when it is reordered inside Done or moved to another Done list, then no completed email is published (changes the same known-issue test as FR-703); when it is moved out of Done to To Do, then none is published. Given an issue in To Do, when it is moved to In Progress, then none is published.
- **FR-706** - Given a parent issue in In Progress whose last child is moved into Done, when the "sync parent and child issues" automation moves the parent through the gRPC move into the same Done list, then the parent's completion date is now and one completed email is published for the parent. Given a parent already in Done moved by the gRPC move to another Done list, then its date is kept and no email is published.
- **FR-707** - Given an issue in To Do, when a move into Done fails at the database (failure forced in the test), then its completion date is unchanged and no completed email is published. Given a move refused by the authorization step, then nothing is stored or published. Given a move to sprint into a Done list refused by a sprint rule of spec #56 (the sprint is Completed), then no issue gets a completion date and no email is published.
- **FR-711** - Given a Scrum board, when a Member creates list "Released" with category `DONE`, then the list is stored with `DONE`; when they create "Review" with no category, then it is stored with `TODO`.
- **FR-712** - Given a Retrospective board, when a create list request names `TODO`, then the answer is 409 and no list is created. With no category named, the list is created with `TODO`, as today.
- **FR-713** - Given any board, when a create list request or a change category request names category `7`, then the answer is an input refusal and nothing changes. Given a change category request with no `cardStatus`, then the answer is an input refusal and nothing changes.
- **FR-714** - Given list "Review" with `TODO`, when a Member changes it to `IN_PROGRESS`, then the answer is 200 with `Succeeded=true`, and the next board load, the board lists query and the issue view's lists return `IN_PROGRESS` for it. Given an archived list "Old" with `TODO`, when a Member changes it to `DONE`, then it is stored with `DONE`.
- **FR-715** - Given list "Review" with two issues and no completion dates, when it is changed to `DONE`, then both issues are done and still have no completion date, and no completed email is published. Given a Done list with an issue dated D, when it is changed to `TODO` (another open Done list exists), then the issue is not done and its completion date is still D.
- **FR-716** - Given a Retrospective board, when a change category request names one of its lists, then the answer is 409 and the list keeps `TODO`.
- **FR-717** - Given a board whose only open Done list is "Done" and an archived Done list "Old Done", when a change category request sets "Done" to `TODO`, then the answer is 409 and "Done" stays `DONE`. Given a second open Done list "Released", the same request succeeds.
- **FR-718** - Given a board whose only open Done list is "Done", when a list status request archives it, then the answer is 409 and the list stays open; the same for status `Deleted`. Given a second open Done list, archiving "Done" succeeds.
- **FR-719** - Given list "Review" with `TODO`, when a Member changes it to `TODO`, then the answer is 200 with `Succeeded=true`, the list is unchanged and no list category changed message is published.
- **FR-720** - Given a board open in two browsers, when a Member changes a list's category, then the board's live viewers receive the list category changed message with the board, the list and the new category; a refused request publishes nothing.
- **FR-721** - Given a database at the previous release with lists of category `TODO`, `IN_PROGRESS`, `DONE` and empty, and issues with completion dates, when the migrations run, then every empty category is `TODO`, the others are unchanged, every completion date is unchanged, and a list can no longer be stored without a category. Verified on SQL Server and PostgreSQL.
- **FR-722** - Given an Active sprint with issue A in team-added Done list "Released" and issue B in To Do, when the sprint is completed to the backlog, then A stays in "Released" in the completed sprint and only B moves. Given issue C in an archived Done list "Old Done" of the same sprint, then C also stays.
- **FR-723** - Given an Active sprint with dates and an issue of 5 story points moved into "Released" (`DONE`) on the sprint's third day, when the sprint's burndown is read, then the remaining story points drop by 5 on the third day. Given an issue that entered Done and then left it, then its story points are not subtracted (FR-702 emptied its date). Today's burndown code already works this way once dates are set; the test proves it for a team-added Done list.
- **FR-724** - Given an issue in "Released" (`DONE`) with a member who opted into completed emails, when the Notifications service processes its completed email, then it sends the email to that member.
- **FR-731** - Given a Scrum board, when a Member opens create list, then the dialog shows a category select with To Do selected and the options To Do, In Progress, Done; choosing Done sends `DONE`.
- **FR-732** - Given a board with lists of each category, then each list header shows "To Do", "In Progress" or "Done" with its colour; a Member sees a change category action in the list menu, an Observer does not.
- **FR-733** - Given a board with one open Done list, then its archive action and its change to To Do or In Progress are disabled; after a second list is made Done, both are enabled on both lists.
- **FR-734** - Given a Retrospective board, then no list header shows a category and the list menu has no category action.
- **FR-741** - Given issues in lists of each category, when the sprint view, the work items, the issue view's status select and the child issues table are shown, then each shows the list title with the category's colour and icon, and the category name as tooltip and accessible name; the colour and icon choice is covered by a client unit test of the helper.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-701 | Correctness | Every completion date the Harmony Api writes after this change has `DateTimeKind.Utc` and equals the `TimeProvider`'s UTC now at the write, to the tick, in unit tests with a fixed clock. No code path writes `DateTime.Now` into a completion date (checked in review by a search of `src/`). |
| NFR-702 | Reliability | No request that a rule in this spec refuses is answered with a 5xx status. Each refusal (FR-712, FR-713, FR-716, FR-717, FR-718) has a handler test that asserts its result code and message, and the Api integration tests assert the HTTP status (409, or 200 with `Succeeded=false`) for FR-712, FR-713, FR-716, FR-717 and FR-718. |
| NFR-703 | Concurrency | Two requests that each take away a different one of a board's last two open Done lists (any mix of change category and archive), released together, end with exactly one succeeded, one refused with 409, and one open Done list left. Verified on SQL Server and PostgreSQL in the integration tests. A request waits for the board lock at most the database command timeout (default 30 s), as ADR 2026-12-08 rule 5 says. |
| NFR-704 | Data migration | The upgrade needs no manual step on either provider, runs in one migration per provider, and changes only the list category column and its empty values. On a copy with 10,000 lists it completes in under 60 seconds (measured once on each provider in the integration tests' containers, logged, not a CI gate). |
| NFR-705 | Accessibility | The category is never shown by colour alone: every coloured status also shows an icon that differs per category and the category name (in the list header as text; away from the board as tooltip and accessible name), meeting WCAG 2.2 success criterion 1.4.1 (Use of Color). |
| NFR-706 | Security | The new change category action declares the list as its primary resource and needs change access, so the existing authorization tests (spec #27: anonymous, non-member, Observer, public reader, refused-changes-nothing) cover it once its line is in the authorization matrix. |

## Design

### Components affected

See [docs/architecture/overview.md](../../architecture/overview.md).

- **Harmony.Domain:** a list's category becomes required. The completion rule (enter, leave or move inside Done, with now as input) lives in one place that every placement action calls, so each path cannot drift again. Whether it sits on the card entity or in one Application service is the plan's choice.
- **Harmony.Application:** create list gains an optional category; a new change category command; list status refuses to remove the last open Done list. Change category and list status take the board lock (ADR 2026-12-08: the board row owns every list the "last open Done list" check reads). Every handler of a placement action applies the completion rule and publishes the completed email after its save when the issue entered Done. The move card handler stops writing the date in a second save after the move: date and move are stored in one save.
- **Harmony.Infrastructure:** the card service's move to sprint, add to sprint, reactivate and move to backlog apply the same rule. The seeder's sample lists get categories (TESTING becomes `IN_PROGRESS`) and its sample issues in Done get completion dates.
- **Harmony.Api:** the gRPC `MoveCardToList` applies the rule and publishes the completed email; one new REST action.
- **Harmony.Persistence.Migrations.SqlServer / .PostgreSql:** one migration each (Data model).
- **Harmony.Automations:** no change. It already moves the parent through the gRPC move, which now sets the date and sends the email (FR-706).
- **Harmony.Notifications:** no change. It already decides "done" at send time from the issue's list category (`IsCompleted` in gRPC `GetCard`) and collapses repeats for the same issue within 10 seconds; FR-724 adds the missing test.
- **Harmony.SignalR / Harmony.Client.Infrastructure:** one new board message (list category changed). The colour helper maps the three categories to three colours.
- **Harmony.Client:** create list dialog, list header and menu, and the views of FR-741.

### API contract

Enum values travel as numbers, as today (no string enum converter): `TODO` = 0, `IN_PROGRESS` = 1, `DONE` = 2.

| Endpoint | Change | Success | Refusals |
|---|---|---|---|
| `POST api/Lists` | Body gains `CardStatus` (nullable number). Absent or null means `TODO`. | 200, `Succeeded=true`, the created list with its category | Input refusal for an unknown value (FR-713); 409 when a category is named on a Retrospective board (FR-712). |
| `PUT api/BoardLists/{id:guid}/category` (new) | Route `id` is the list. Body `{ "cardStatus": <number> }` (required). Declares the list as primary resource, writes its owning board, needs change access. | 200, `Succeeded=true`, response `{ boardId, listId, cardStatus }`, message "List category updated" | Input refusal for an unknown or missing value (FR-713); under the board lock, 409 for a Retrospective board (FR-716), then 409 for the last open Done list (FR-717). |
| `PUT api/Lists/{id:guid}/status` | No shape change. | as today | New: under the board lock, 409 when archiving or deleting the board's only open Done list (FR-718). |
| Board, board lists, load list, load card, sprint cards queries | No shape change. `CardStatus` of a list is never null after the upgrade. | | |
| gRPC `CardService.MoveCardToList` | No shape change. Applies the completion rule (FR-706). | | |

The new action gets a line in `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md`: `| api/BoardLists/{id:guid}/category | PUT | resource | refused | refused | - | access=change; id=list |`.

### Data model

- `BoardLists.CardStatus` becomes **not null**. The migration first sets every null value to 0 (`TODO`), then alters the column, on SQL Server and PostgreSQL. No default value constraint: the Api always writes a value.
- `Cards.DateCompleted`: no schema change. From this release it holds UTC values; older values stay as stored (may be server local time).
- No new tables or indexes.

### Events and integrations

- **Completed email** (`CardCompletedNotification`, email queue): shape unchanged; now published by every placement action that makes an issue enter Done, once per entry, after the save (ADR 2026-12-08 rule 4 where a board lock is held).
- **`CardMovedMessage`:** unchanged; `IsCompleted` already follows the destination list's category.
- **List category changed** (new, SignalR routing key, `NotificationType` gains one value): `{ BoardId, ListId, CardStatus }`, published after the commit; the SignalR service pushes it to the board group, like `BoardListTitleChanged`.

### UX notes

- **Create list dialog:** a Category select under the name: To Do (default), In Progress, Done. Not shown for a Retrospective board (the create menu is already hidden there).
- **List header:** a small chip with the category name in its colour replaces today's "Items on this list will be considered as DONE" check icon. The list menu ("...") gains "Change category" with the three options; the current one is marked. Archive and the other categories are disabled with a tooltip "A board needs at least one Done list" for the board's only open Done list. The "+" add card stays hidden on Done lists, as today.
- **Edit list:** the client has no edit list dialog; the title is edited inline, as today. The category is changed from the list menu, so no dialog is added.
- **Colours and icons** (MudBlazor): To Do `Color.Default` (grey) with an empty circle, In Progress `Color.Info` (blue) with a half-filled circle, Done `Color.Success` (green) with a check. Colour never appears without the icon and the category name (NFR-705).
- **Away from the board (open question 2):**
  - Sprint view "Status" column: the list title as a chip with its category colour and icon, the category name as tooltip; the existing done check icon stays.
  - Work items: the existing list chip gets the three colours and icons (To Do changes from blue to grey).
  - Issue view: the Status select shows each list with its category colour and icon.
  - Child issues table: the list title as a chip with its category colour and icon.
  - Workspace timeline: unchanged (already coloured by Done).
  - Backlog: no change; backlog issues have no list and their status is the backlog itself.
  - Search results: no change; the issue key chip already marks done issues (see Flagged concern 2).
- **Cards on the board:** no done marker (intent).
- **A board with no open Done list** (its Done list was archived before the upgrade): no rule refuses making a list Done (FR-714), so the team marks one from the list menu. Until then sprint completion counts every issue as unfinished, as today, and FR-733 disables nothing.

## Standards and policies applied

- **No `dotnet-instructions` standard is installed** (AGENTS.md, Standards). The spec follows the surrounding code: Mediator commands with `IResourceRequest` declarations, the result envelope, `IStringLocalizer` messages, SignalR messages per board change.
- **[ADR 2026-12-08 check-then-write rules lock the owning row](../../adr/2026-12-08-check-then-write-rules-lock-the-owning-row.md):** "a board keeps at least one open Done list" reads every list of the board and then writes one, so change category and list status lock the board row first (`IBoardLock`, the owning row since spec #56), with only the database inside the lock and the SignalR message after the commit (FR-717, FR-718, FR-720, NFR-703). No new ADR is needed.
- **[ADR 2026-11-30 board and workspace membership authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) and spec #27:** the new action declares the list as primary resource with change access; the rules that need stored data (board type, last Done list) stay in the handler (ADR rule 5) and answer 409 (NFR-706).
- **[ADR 2026-11-25 SQL Server and PostgreSQL](../../adr/2026-11-25-sql-server-and-postgresql.md):** one migration per provider and integration tests on both (FR-721, NFR-703, NFR-704).
- **[ADR 2026-11-26 test traceability tags](../../adr/2026-11-26-test-traceability-tags.md):** the three R-18 known-issue tests in `MoveCardCommandHandlerCharacterizationTests` lose `_KnownIssue`, assert the new rule and gain the Requirement traits named in the scenarios; tests that already prove a requirement here (for example `Handle_IntoDoneList_SetsDateCompletedAndSendsTheCompletedEmail`, `Handle_OutOfDoneList_ClearsDateCompleted`) gain its trait.
- **WCAG 2.2, 1.4.1 Use of Color:** NFR-705.

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | Placement actions do not take the board lock. A move that reads a list as Done while another request changes that list's category can store a completion date on an issue in a list that just became To Do (or none on one that just became Done). The window is one request; the next move of the issue applies the rule again. Locking every card move on the board row would serialize all card edits on a board. Same shape as spec #56, Flagged concern 1. | chsakell (tech lead) | Open. Recommendation: accept; record under ADR 2026-12-08's follow-up work with #56's concern. |
| 2 | Algolia search entries store whether an issue is complete when the issue is indexed. A category change does not re-index the list's issues, so with Algolia the search chip shows the old state until each issue is next changed. The database search reads the category live and is not affected. The gRPC move does not update the search index today either. | chsakell (product owner) | Open. Recommendation: accept for this item (search chip only); re-index on category change is a later roadmap item. |
| 3 | Completion dates recorded before the upgrade may be in server local time, and issues already in Done may have none (intent). Reports read them as they are until R-19. Issues in a list changed to Done have no completion date, and issues in a Done list changed to To Do keep theirs until their next placement action (FR-715, FR-702), so the burndown (FR-723) can count them on that date. | chsakell (product owner) | Accepted by the intent for older dates (owner, 2026-12-30). Category changes: open, see Open questions. The upgrade notes say so. |
| 6 | The intent names the backlog as a view that shows the category. Backlog issues have no list, so the spec shows nothing there (UX notes). Search keeps its existing done chip. | chsakell (product owner) | Open. Recommendation: accept; showing "Backlog" is the backlog view itself. |
| 7 | FR-723 widens the intent's scope slightly: the burndown already counts by completion date, so it counts team-added Done lists once their issues get dates; the spec only adds a test. Other report fixes stay in R-19. | chsakell (product owner) | Open. Recommendation: accept; no report code changes. |
| 4 | Rolling back the application without rolling back the migration fails list creation, because the previous version writes a null category into a column that no longer accepts one. | chsakell (tech lead) | Open. Recommendation: accept; the rollback steps under Rollout run the migration's down step first. |
| 5 | Bulk actions (move to sprint into a Done list, reactivate cards into a Done list) now publish one completed email per issue that enters Done, where today they send none. | chsakell (product owner) | Open. Recommendation: accept; it is the intent's "once each time an issue enters Done", and the Notifications service already collapses repeats per issue. |

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| When a list's category changes to or from Done, do its issues gain or lose their completion date, and is the completed email sent? | Assumed: no. The change changes meaning, not history (Jira practice, intent): no dates change and no email is sent (FR-715). Owner to confirm in review. | chsakell |
| Which views away from the board show the status category, and how? | Answered from the code: the sprint view, work items, the issue view's status and the child issues table show the list title with the category's colour, icon and name; the workspace timeline and search already mark done; the backlog has no list to show (UX notes, FR-741, Flagged concern 6). | chsakell |
| Can a list be created on a Retrospective board with a category through the Api? | Assumed: no, it is refused (FR-712); without a category it is created as today. The client never offers it. | chsakell |

## Out of scope

- Configurable workflows and allowed transitions between lists (roadmap Later).
- Correcting the burndown and other reports (R-19), beyond FR-723 counting team-added Done lists.
- The other automation fixes (R-21): disabled automations, sum-up, auto-assign.
- A resolution such as "won't do" or "duplicate" (R-27).
- The full history of moves (R-26).
- Rewriting stored completion dates, or giving issues already in Done a date.
- Re-indexing search entries when a category changes (Flagged concern 2).
- A done marker on cards on the board.
- Changing the categories of Retrospective board lists, or offering them.

## Rollout

- **Migration order:** deploy runs the new migration on startup as today; it backfills empty categories with `TODO` and then makes the column required. No manual step.
- **Backward compatibility:** `POST api/Lists` gains an optional field; old clients get `TODO` lists, as they effectively do now. One new endpoint. `PUT api/Lists/{id}/status` gains one 409. No response field changes shape; list `CardStatus` is no longer null.
- **Rollback:** run the migration's down step (the column accepts null again; backfilled values stay `TODO`), then deploy the previous version (Flagged concern 4).
- **Known-issue tests:** the three R-18 tests from #57 change as the scenarios of FR-701 and FR-703/FR-705 say, and the R-18 entries in `docs/roadmap.md`'s known-issue list are removed.
- **Communication:** update `harmony-docs/guide/boards/board-lists.md` (choose and change a category, a board keeps one Done list, archiving the last Done list is refused) and `guide/scrum/create.md` (any Done list counts as done) in the same release, as a pull request in the harmony-docs repository linked from this feature's pull request. Release and upgrade notes: existing lists without a category become To Do, so teams re-mark their own done lists; older completion dates may be in server local time; completed emails are no longer repeated on reorders.
