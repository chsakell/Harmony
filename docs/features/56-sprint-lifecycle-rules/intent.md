---
id: 56
title: The server enforces the sprint lifecycle
artifact: intent
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-12-28
source: "#56 (roadmap R-17)"
---

# Intent: The server enforces the sprint lifecycle

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

A sprint moves from Idle to Active to Completed. Only the user interface knows the rules of each step. A request that does not come from the user interface, or that comes from an old or stale screen, can break them:

- A completed sprint can be started again. A sprint can also be started without start and end dates.
- Completing a sprint brings archived issues back into the next sprint or the backlog.
- If the request chooses no destination for unfinished issues, they stay inside the completed sprint. Nobody sees them again.
- "Move to a new sprint" creates a sprint without dates. If creating that sprint fails, the request crashes with a server error instead of a message.
- Completing a sprint takes several steps that are not saved together. If one step fails, some issues have moved and others have not, and the sprint may still be open.
- Harmony does not record when a sprint was actually completed. Reports can only use the planned end date.
- A completed sprint's dates can still be edited, so its history and reports change after the fact.
- A sprint cannot be deleted. A sprint that was created by mistake, and never started, stays in the list forever.

Evidence: the characterization tests from #57 (R-05) record these behaviours as known issues. They are listed in roadmap item R-17.

## Who is affected

- **Scrum teams** (board Admins and Members) who plan, start and complete sprints. Today they can lose track of issues or get half-completed sprints.
- **Product owners and managers** who read sprint reports and burndown charts. They need the sprint's history to stay as it was.
- **Integrators** who call the API directly. They get a clear refusal instead of silent damage or a server error.

Teams keep working the same way in the user interface. The only new things they see are clear messages when an action is not allowed, and a way to delete an Idle sprint.

## Desired outcome

The server enforces the lifecycle, whatever the source of the request:

- **Start:** only an Idle sprint of that board can start, and only when it has start and end dates. A board can have several Active sprints at the same time (owner's decision, 2026-12-28).
- **Complete:**
  - Only an Active sprint can be completed.
  - Every unfinished issue goes to one destination: the backlog, an Idle sprint of the same board, or a new sprint that has dates.
  - Archived issues stay archived and do not move.
  - Harmony records the actual completion time.
  - Completion either fully happens or does not happen at all.
- **Edit:** a completed sprint keeps its dates.
- **Delete:** a team can delete an Idle sprint from the Sprints view. Active and completed sprints cannot be deleted.
- A refused action gets a clear message, never a server error.

### Success measures

- Every R-17 known-issue characterization test from #57 changes to prove the new rule.
- No sprint action answers with a server error for a request the rules refuse.
- After any failed completion, the sprint and all its issues are exactly as they were before the request.

## Scope

- **In scope:** the rules for starting, completing, editing and deleting a sprint, in the API and in the user interface. Recording the completion time. Updating the user guide's Sprints page (harmony-docs).
- **Out of scope:**
  - Which statuses count as "done" (roadmap R-18). This work keeps today's meaning of unfinished.
  - The burndown chart and other report fixes (R-19). They will use the completion time recorded here.
  - Rules for adding issues to a sprint or removing them, outside sprint completion.
  - A general way to save several steps together for every feature (R-23).

## Constraints

- Self-hosted installs run on SQL Server or PostgreSQL. Both must work, and existing data must upgrade without manual steps.
- Every new or changed API action keeps today's board authorization rules (spec #27).
- Sprints that already exist were created under the old rules (for example, completed without dates). They must keep working.

## Affected systems

- Harmony Api (sprints and their issues) and its database on both providers.
- The Blazor client: the Sprints and Sprint views and the complete-sprint dialog.
- The user guide in harmony-docs: `guide/scrum/sprints.md`.

## Open questions

- [ ] Which Active sprint does the board show when there are several? Today it shows an arbitrary one. - spec, owner to confirm
- [ ] What happens to the issues of a deleted Idle sprint: back to the backlog, or is deletion refused while the sprint has issues? - owner
- [ ] Which completion time do existing completed sprints get, since it was never recorded? - owner
- [ ] Can the dates of an Active sprint still change, or only the end date? - owner
- [ ] Proposed approach to evaluate in the spec: the "new sprint" option takes its dates from the request, instead of being created without dates. - spec
