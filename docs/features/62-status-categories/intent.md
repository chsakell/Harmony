---
id: 62
title: Every list has a status category, and completion dates are reliable
artifact: intent
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-30             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-12-30
source: "#62 (roadmap R-18)"
---

# Intent: Every list has a status category, and completion dates are reliable

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

Harmony decides whether an issue is done from the list it sits in. Only the three lists a new board starts with (To Do, In Progress, Done) carry that meaning. A list a team adds later has no meaning at all, and nobody can give it one, in the user interface or the API.

- A team that adds "Released" or "Closed" can never have issues counted as done there. Sprint completion treats them as unfinished, the burndown never burns them down, and the completed email never goes out.
- Every move inside a Done list, even a reorder, sets the completion date again, in the server's local time instead of UTC. The "card completed" email is sent again each time.
- When an automation moves an issue to Done (for example "sync parent and child issues"), no completion date is set.
- Every report that uses completion dates, including the burndown, is therefore wrong.

Evidence: the characterization tests from #57 (R-05) record the completion-date behaviours as known issues. They are listed under R-18 in the roadmap.

## Who is affected

- **Scrum and Kanban teams** (board Admins and Members) who shape their own workflow. Today they must keep the default Done list or lose completion tracking.
- **Product owners and managers** who read sprint reports and burndown charts, and rely on completion dates.
- **Issue members** who receive the completed email. Today they can get it several times for one issue.
- **Self-hosters** upgrading an existing installation.

Teams gain one new task: choosing the category of the lists they add. Everyone else keeps working as today.

## Desired outcome

- Every list on a board belongs to one status category: To Do, In Progress or Done. A team chooses it when it creates a list and can change it later.
- An issue is done when it is in a list of the Done category, whatever the list is called.
- An issue gets its completion date, in UTC, when it enters a Done list, and loses it when it leaves. Moving it inside Done, or between two Done lists, keeps the date.
- The same rules apply when a person moves an issue and when an automation moves it.
- The completed email is sent once each time an issue enters Done.
- On upgrade, the default lists keep their category. Every other existing list becomes To Do (owner's decision, 2026-12-30), and teams re-mark their done lists themselves.

Decided by the owner on 2026-12-30, following common practice in Jira and Trello:

- **A board keeps at least one Done list.** Sprint completion and reports need one, as a Jira board always has a done column. Archiving or re-marking the last Done list is refused. A board that has none today, because its Done list was archived, can mark one.
- **Stored completion dates stay as they are.** The server's time offset at the time they were recorded is unknown, and Jira does not rewrite history either. The upgrade notes say older dates may be in server local time. Issues already in Done without a completion date keep none.
- **Retrospective boards have no categories.** They are discussion boards, like a Trello board, not a workflow. Their lists keep today's fixed meaning and do not offer the choice.
- **Board Members can set a list's category**, the same right they need to create a list today. Observers and public readers cannot.
- **Cards on the board get no done marker**, because the column already says it. Wherever an issue's status is shown away from the board (backlog, sprint, work items, issue view), it shows its category, as Jira colours a status grey, blue or green.

### Success measures

- Every R-18 known-issue characterization test from #57 changes to prove the new rule.
- An issue moved into a team-added Done list counts as done in sprint completion, the burndown and the completed email.
- Reordering issues inside Done sends no email and changes no completion date.

## Scope

- **In scope:** choosing and changing a list's category, in the API and the user interface. Showing the category of an issue's status away from the board. Completion dates and the completed email for user and automation moves. The upgrade of existing lists on both database providers. Updating the user guide (harmony-docs: board lists, and creating Scrum boards).
- **Out of scope:**
  - Configurable workflows and allowed transitions between lists (roadmap Later).
  - Correcting the burndown chart and other reports (R-19). They will use the dates made reliable here.
  - The other automation fixes (R-21): disabled automations, sum-up, auto-assign.
  - A resolution such as "won't do" or "duplicate" (R-27).
  - Recording the full history of moves (R-26).

## Constraints

- Self-hosted installs run on SQL Server or PostgreSQL. Both must work, and existing data must upgrade without manual steps.
- Every new or changed API action keeps today's board authorization rules (spec #27).
- Sprint completion rules from #56 (R-17) stay as they are; only the meaning of "unfinished" follows the new categories.

## Affected systems

- Harmony Api (lists, issue moves, sprint completion) and its database on both providers.
- Harmony Automations, which moves issues through the Api.
- Harmony Notifications (the completed email).
- The Blazor client: create list, edit list and the board view.
- The user guide in harmony-docs: `guide/boards/board-lists.md` and `guide/scrum/create.md`.

## Open questions

- [ ] When a list's category changes to or from Done, do the issues already in it gain or lose their completion date, and is the completed email sent for them? Common practice (Jira) changes the meaning, not the history: no dates or emails change. - spec, owner to confirm
- [ ] Which views away from the board show the status category, and how? - spec
