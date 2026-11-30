---
id: 27
title: Board, card and workspace authorization
artifact: intent
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-11-30
source: "#27 (roadmap R-08)"
---

# Intent: Board, card and workspace authorization

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

Since #25 every core API call needs a login, but a logged-in user can still use any workspace or board, as long as they know its ID.

- **No membership check.** Any logged-in user can read, change, archive or move cards, lists, labels, checklists, comments, sprints and attachments on another team's board. The authorization matrix from R-04 records **80 resource endpoints that let a non-member in** today. Only two board reads check access, and even those let a non-member change things through other calls.
- **Anyone can take over a board.** A user can add themselves to any board as Admin, change other members' roles or remove them. Workspace members can likewise be added and removed by anyone.
- **Board roles mean nothing.** Admin, Member and Observer are stored and shown in the board's share dialog, but nothing enforces them: an Observer can change everything.
- **Visibility means nothing for changes.** A Private board's content can be changed by anyone who has its ID, and a Public board can be changed by every user of the server.
- **Access changes are slow to apply.** A removed member keeps access to the board view for up to five minutes, because the access answer is remembered.
- **The client chooses the board.** Some sprint requests take the board from the request body, so the server checks (or would check) a board the caller picked.

Evidence: roadmap R-08; `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` (80 `gap R-08` marks); `docs/architecture/overview.md` (Known issues); `harmony-docs/guide/workspaces/members.md`, which already promises that only a workspace admin manages members.

## Who is affected

- **Teams on a shared server:** their boards and workspaces are protected from users outside the team. This is the main benefit.
- **Board Admins:** become the only people who can add, remove or change the role of board members.
- **Observers:** can view a board and its cards but can no longer change anything, comments included.
- **Users who are not members:** can no longer use a workspace or board they do not belong to. They can still view a Public board, but not change it.
- **Workspace creators:** become the only people who manage a workspace's members, name and status.
- **Maintainers and reviewers:** every new endpoint that names a board, card, list or workspace is checked, and the matrix proves it.

## Desired outcome

- A user can use a workspace or board only if they may see it: a member of a Private board, a member of the workspace for a Workspace board, and anyone logged in for a Public board.
- Only board members with the Member or Admin role can change a board and its content. Observers and non-members on a Public board can only read.
- Only a board Admin can add, remove or change the role of board members. Nobody can raise their own role.
- Only the workspace's creator can add or remove its members, rename it or change its status.
- The server works out which board a card, list, label, checklist, comment, sprint or attachment belongs to. It never trusts a board or workspace named by the caller.
- Removing a member, changing their role or changing a board's visibility takes effect on their next request.
- A refused request gets a real "forbidden" or "not found" answer, not a success response that carries an error.
- Internal calls from other Harmony services and health probes keep working as they do today.

### Success measures

- The matrix's non-member known-gap count drops from 80 to 0, and the Api tests pass.
- New matrix rules prove that an Observer is refused on every change, that only a board Admin manages board members, and that only the workspace creator manages a workspace.
- The full application still starts with `dotnet run --project src/Aspire/Harmony.AppHost`. A board member can open a board, move a card, comment and run a sprint, and an Observer can open the board.
- Build, unit, integration and Api tests pass, with no code warnings above the baseline.

## Scope

- **In scope:** membership and role checks for every workspace, board, list, card and sprint request of the core API; board member management limited to board Admins; workspace management limited to the creator; read-only access for Observers and for non-members on Public boards; clearing the remembered access answer when access changes; taking the board from the server, not the request; the matrix, `docs/architecture/overview.md`, `docs/roadmap.md` and the GitBook pages on board and workspace members.
- **Out of scope:**
  - Workspace roles (Admin, Member) stored in the data: a later item, if the creator rule is not enough.
  - Authentication between Harmony services and the core API's internal calls: R-09.
  - Login and board checks on the Automations, SourceControl and SignalR services: R-10.
  - Downloading files from the public files folder: R-13.
  - The shape of every other error response, validation and route-versus-body IDs outside these checks: R-24.
  - Hiding buttons in the client that a user's role does not allow. Desirable, but the server's refusal is what protects the data.

## Constraints

- **High-risk:** security change; the tech lead approves every gate (`sdlc:high-risk`).
- **Do not break the internal calls.** Automations and Notifications call the core API without a user login. They must keep working until R-09 secures those calls.
- **No data model change.** Board roles, board visibility and the workspace creator already exist.
- **Contract change:** refusals return 403 or 404 instead of 200 with an error, and some sprint requests stop accepting a board from the body. The client changes in the same pull request where needed. This overlaps R-24; whichever lands first sets the status codes.
- Prove every change with a failing matrix row first, and never skip a test. The known-issue test for an unknown board's access check changes on purpose to expect a refusal. Build at 0 errors with no warnings above the baseline, and formatting passes for changed files.

## Affected systems

- The core API: the handlers and controllers for workspaces, boards, lists, cards, checklists, comments, labels, links, sprints, retrospectives, files and advanced search, and the board-access check and its cache.
- The Blazor client, where a request changes shape or must handle a refusal.
- The Api and infrastructure integration tests and the authorization matrix.
- Docs: `docs/architecture/overview.md`, `docs/roadmap.md`, and `harmony-docs/guide/boards/members.md` and `guide/workspaces/members.md` for the role rules.
- Not changed: the gateway, the other services, the data model.

## Open questions

- [ ] Proposed approach to evaluate in the spec: one request pipeline step that checks membership for every request naming a board, card, list or workspace, instead of a check in each handler. - chsakell, in the spec
- [ ] Who may create a board in a workspace: any workspace member, or only the creator? And who may create a workspace: any logged-in user, as today? - chsakell, in the spec
- [ ] Should a non-member get 403 or 404? 404 hides that the board exists; 403 is clearer for a Public board that is read-only. - chsakell, in the spec
- [ ] May the last board Admin leave, or be demoted? Who is the board's first Admin when it is created? - chsakell, in the spec
- [ ] What must card search and advanced search return: only cards from boards the caller may see? - chsakell, in the spec
- [ ] How do the internal calls from Automations and Notifications, which carry no user, pass the new checks until R-09? - chsakell, in the spec
