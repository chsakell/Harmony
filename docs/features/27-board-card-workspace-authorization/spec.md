---
id: 27
title: Board, card and workspace authorization
artifact: spec
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-11-30   # <name>, <YYYY-MM-DD> - filled in when the sdlc:spec-approved label is added
created: 2026-11-30
intent: ./intent.md
---

# Spec: Board, card and workspace authorization

## Summary

The core API stops letting any logged-in user act on any workspace or board whose ID they know. Today it lets them in.

- A user can use a workspace only as its member, and a board only if they may see it.
- Only Members and Admins change a board. Observers, and users outside the workspace on a Public board, only read.
- Only a board Admin manages board members, and only among the workspace's members.
- Only the workspace's creator manages the workspace and brings new people into it.
- The server finds the board from the card, list, sprint or other item that the request names, and never trusts a board ID the caller sends.
- Refusals are real 404, 403 or 409 responses, and access changes apply on the next request.

The authorization matrix proves it. Its non-member known-gap count drops from 80 to 0, and new rules check Observers, public readers, Members, workspace members and the creator. Calls from the other services over gRPC keep working as today until R-09. This is a high-risk change (`sdlc:high-risk`): the tech lead approves every gate. See [intent.md](./intent.md).

## Definitions

Terms from [spec #22](../22-api-authorization-matrix/spec.md) and [spec #25](../25-authenticated-by-default-api/spec.md) keep their meaning:

- the system and its commands: **Harmony Api**, **Api test command**, **test host**, **harness**, **login**, **result envelope**, **recording publisher**, **the six gRPC services**, **smoke run**;
- the matrix: **matrix file**, **line**, **scope** (`public`, `self`, `resource`, `administration`), **rule**, **row**, **row outcome** (refused, let in, inconclusive), **known gap** and **known-gap mark**, `_KnownIssue` rows, **baseline**;
- fixtures and users: **fixture** (a workspace with a board and one item of each kind, created for one request), **owner request** (spec #22 FR-033), **owner**, **non-member**, **plain user**;
- the 401 bodies and the **permission 403 body** (spec #25 NFR-106).

| Term | Meaning |
|---|---|
| **Requirement IDs** | This spec numbers from FR-201 and NFR-201, so that IDs stay unique in the Api test project. Spec #22 uses FR-001 to FR-051, and spec #25 uses FR-101 to FR-140. |
| **Workspace creator** | The user who created the workspace, stored with it (`Workspace.UserId`). Each workspace has exactly one. Being the creator gives no rights on the workspace's boards. |
| **Workspace member** | A user with a membership row for the workspace. The creator always counts as one. |
| **Workspace status** | Active or inactive, as stored today. This feature does not change what an inactive workspace allows. |
| **Board member** | A user with a membership row for the board. The row holds their **board role**: Admin, Member or Observer. A role applies to that board only. |
| **Backlog card** | A card that is in a Scrum board's backlog, not on a list. It is tied to its board through its issue type, which belongs to one board. |
| **Board item** | Anything that belongs to one board: a list, a card (on a list or in the backlog), a checklist, a checklist item, a comment, an attachment, a link, a label, an issue type, a sprint, or a retrospective board. |
| **Parent board** | The board that a retrospective board was created from. A retrospective board's own visibility and membership rows are ignored for access (FR-209). |
| **Owning board** | The board a board item belongs to, worked out by the server from the stored data, never from the request: <br>- a list, label, issue type or sprint has its own board; <br>- a card's board is its list's board, or for a backlog card its issue type's board; <br>- a checklist, comment or attachment uses its card's board; <br>- a checklist item uses its checklist's card; <br>- a link uses its source card. <br>For a retrospective board, access uses its parent board. |
| **Access level** | What a user may do on a board, decided in this order: <br>1. A board member has their board role. <br>2. On a board with Workspace or Public visibility, a workspace member who is not a board member counts as a **Member** (decided by chsakell, 2026-11-30, for Workspace boards; Public boards are included because Public is wider than Workspace). <br>3. On a Public board, any other logged-in user is a **public reader**. <br>4. Anyone else has **no access**. |
| **See, change, manage** | A user **can see** a board if their access level is Admin, Member, Observer or public reader. They **can change** it if it is Admin or Member. They **can manage its members** only as Admin. A user can see a workspace if they are its member, and can **manage** it if they are its creator. |
| **Required access** | The value a `resource` line of the matrix states (FR-260, Design, *Required access per line*): `read`, `change`, `board-admin`, `workspace-member` or `workspace-creator`. A **read request** or **change request** is a request to a line whose required access is `read` or `change`. |
| **Declared IDs** | The IDs in a request that name its workspace, board or board items, which each request type declares (NFR-202). Other IDs in a request are not checked by this feature. |
| **Hidden** | The response 404 with the not-found body (NFR-205). It is given when the caller cannot see the workspace, board or board item, when a declared ID names nothing, and when a second board item is not on the owning board (FR-207). These cases are not told apart. |
| **Forbidden** | The response 403 with the forbidden body (NFR-205). It is given when the caller can see the item but their access level does not allow the request. |
| **Conflict** | The response 409 with the conflict body (NFR-205). It is given when an allowed request would leave a board without an Admin or a workspace without its creator. |
| **Internal call** | A request served by one of the six gRPC services, which are explicitly anonymous until R-09 (spec #25). |
| **Trusted-client header** | The `harmony-trusted-client` header (spec #25). Any caller can send it. |
| **Board-access check** | The existing visibility check, `HasUserAccessToBoard`. It sits behind the gRPC `BoardService.HasUserAccessToBoard` method and two board reads. |
| **Harness users** | Users the harness creates for the new rules. Each is a plain user: <br>- **Observer**: board role Observer, and a workspace member; <br>- **Board Member**: board role Member, and a workspace member; <br>- **Workspace insider**: a workspace member who is not a board member; <br>- **Public reader**: no membership at all, like the non-member. <br>Design, *Matrix rules*, says which fixture each one is used with. |
| **Fixture visibility** | The visibility of a fixture's board. Every fixture board is Private today (`tests/Harmony.Api.IntegrationTests/Harness/Fixtures.cs`). The new rules also need Workspace and Public fixtures. |

## User stories

### US1 - People outside a team cannot reach its workspaces and boards (P1)

As a team on a shared server, I want every workspace, board and board item request checked against the server's own record of who belongs. Then a user outside the team gets nothing, even when they know the IDs.

- **Why this priority:** it closes all 80 open endpoints. That includes the takeover path, because a non-member who cannot reach a board cannot add themselves to it. On its own it is the useful slice.
- **Independent test:**
  - Run the Api test command filtered to FR-201 to FR-217. Every non-member row is refused with 404, the non-member baseline is 0, and the gRPC services still answer.
  - Run the integration test command filtered to FR-252.
  - In the smoke run, check FR-250 and FR-251: opening a Private board's URL as a non-member shows the lock view.

### US2 - Only board Admins manage board members, and only the creator manages a workspace (P1)

As a board Admin, I want to be the only person who adds, removes or changes the role of board members. As a workspace creator, I want to be the only person who manages the workspace and brings people into it. Then nobody inside the team can promote themselves, remove others or invite outsiders.

- **Why this priority:** after US1, any team member can still make themselves Admin, remove the other Admins, or add strangers. That is the same takeover, now from inside.
- **Independent test:** run the Api test command filtered to FR-223 to FR-226 and FR-230 to FR-234.

### US3 - Observers and public readers only read (P2)

As a board Admin, I want Observers, and logged-in users outside the workspace on a Public board, to see the board but change nothing, comments included. Then the board's roles and visibility mean what the share dialog says.

- **Why this priority:** these users can already see the board. The risk is unwanted changes, not leaked data.
- **Independent test:** run the Api test command filtered to FR-204 and FR-220 to FR-222 and FR-227.

### US4 - Access changes apply on the next request (P2)

As a board Admin or a workspace creator, I want removing someone, or changing their role, to apply to their very next request, so that a removed person cannot keep working for five minutes.

- **Why this priority:** it narrows a window of minutes. US1 to US3 already close the permanent gaps.
- **Independent test:** run the Api test command filtered to FR-240 to FR-243.

## Functional requirements

| ID | Requirement | Story |
|---|---|---|
| FR-201 | While a logged-in user is not a member of a workspace, when they send a request to a `workspace-member` or `workspace-creator` line for that workspace, the Harmony Api shall respond hidden (404). | US1 |
| FR-202 | While a logged-in user cannot see a board, when they send a read or change request whose declared IDs name that board or one of its board items, the Harmony Api shall respond hidden (404). | US1 |
| FR-203 | If a declared ID names no existing workspace, board or board item, then the Harmony Api shall respond hidden (404) with the same body as FR-202. | US1 |
| FR-204 | When a public reader sends a read request for a Public board or one of its board items, the Harmony Api shall respond as it does to a board Member. | US3 |
| FR-205 | While a board has Workspace or Public visibility, when a workspace member who is not a board member sends a read or change request for it, the Harmony Api shall respond as it does to a board Member. | US1 |
| FR-206 | When a request names a board item, the Harmony Api shall decide access with the item's owning board and act on that board. It shall ignore any board or workspace ID that the body or query string carries for it. For a route `api/Board/{id}/...`, the route's board is used. For a route `api/Sprints/{id}/...`, the sprint's owning board is used. | US1 |
| FR-207 | If a request names more than one board item (for example a card and a target list, an issue type, a sprint, a label, or a list of cards), and one of them is on a different board from the owning board, then the Harmony Api shall respond hidden (404) and change nothing. A link's target card is the exception (FR-208). | US1 |
| FR-208 | When a user who can change a card links it to a target card, the Harmony Api shall create the link if the user can see the target card's board, at any access level. If they cannot see it, it shall respond hidden (404), create no link and return no detail of the target card. | US1 |
| FR-209 | When a request names a retrospective board or one of its board items, the Harmony Api shall decide access with the caller's access level on its parent board, for every required access including `board-admin`. | US1 |
| FR-210 | When a logged-in user searches cards with `GET api/Search`, `POST api/Search/advanced` or `GET api/Cards/search`, the Harmony Api shall return only cards from boards the user can see. If `POST api/Search/advanced` or `GET api/Cards/search` names a board the user cannot see, then it shall respond hidden (404). | US1 |
| FR-211 | When a workspace member sends `GET api/Workspace/{id}` or `GET api/Workspace/{id}/boards`, the Harmony Api shall return only the boards in that workspace that the member can see. | US1 |
| FR-212 | When a workspace member sends `POST api/Board` for that workspace, the Harmony Api shall create the board and make the caller its only board member, as Admin. | US1 |
| FR-213 | When a logged-in user sends `POST api/Workspace` with no `WorkspaceId`, the Harmony Api shall create a workspace with the caller as its creator and only member. A request with a `WorkspaceId` is an edit (FR-230, FR-231). If that ID names no workspace, then the Api shall respond hidden (404) and create nothing. | US1 |
| FR-214 | If the Harmony Api refuses a request as hidden, forbidden or conflict, then it shall change no stored data, write no file and publish no broker message for that request. | US1 |
| FR-215 | While a request is an internal call, the Harmony Api shall behave exactly as it does today. It shall apply neither the checks of the authorization step nor the handler rules of FR-224 and FR-226. The board-access check keeps today's visibility rule, apart from FR-252. | US1 |
| FR-216 | When a REST request carries the trusted-client header, the Harmony Api shall apply the same checks as to any other request from the same login. | US1 |
| FR-217 | The matrix shall record 0 non-member known gaps, and every `resource` line's non-member row shall be refused. | US1 |
| FR-220 | While a user's access level on a board is Observer, when they send a change request for that board, the Harmony Api shall respond forbidden (403). | US3 |
| FR-221 | While a user is a public reader of a Public board, when they send a change request for that board, the Harmony Api shall respond forbidden (403). | US3 |
| FR-222 | While a user's access level on a board is Observer, when they send a read request for that board, the Harmony Api shall respond as it does to a board Member. | US3 |
| FR-223 | While a user who can see a board is not its Admin, when they send a request to add, remove, or change the role of a board member, the Harmony Api shall respond forbidden (403). This includes Members acting on their own role, Observers, workspace members without a board role, and public readers. | US2 |
| FR-224 | When a board Admin adds a workspace member to the board with a role, changes a board member's role, or removes a board member, the Harmony Api shall store the change. If the user to add is not a member of the board's workspace, then the Api shall respond forbidden (403) with the "ask the workspace creator" body (NFR-205) and add nobody. | US2 |
| FR-225 | If a request would remove the board's last Admin or change their role, then the Harmony Api shall respond conflict (409) and leave the board's members unchanged. | US2 |
| FR-226 | When a user who can change a board adds a user to one of its cards, the Harmony Api shall handle it this way: <br>- If the added user already has the Admin, Member or Observer access level on the board, the Api shall add them to the card. <br>- If the added user is a workspace member with no access level, and the caller is a board Admin, the Api shall add them to the card and to the board as Member. If the caller is not a board Admin, it shall respond forbidden (403) and add nobody. <br>- If the added user is not a workspace member, the Api shall respond forbidden (403) with the "ask the workspace creator" body and add nobody. | US2 |
| FR-227 | If a user who can see a board edits or deletes a comment they did not write on it, then the Harmony Api shall respond forbidden (403) and leave the comment unchanged. The author's own edits are change requests, so an author who can no longer change the board is refused by FR-220, FR-221 or FR-202. | US3 |
| FR-230 | While a workspace member is not its creator, when they send a request to add or remove workspace members, rename the workspace, change its status, or edit it through `POST api/Workspace` with its ID, the Harmony Api shall respond forbidden (403). | US2 |
| FR-231 | When the workspace creator adds or removes a member, renames the workspace, changes its status or edits it, the Harmony Api shall store the change. | US2 |
| FR-232 | If a request would remove the creator from their own workspace, then the Harmony Api shall respond conflict (409) and change nothing. | US2 |
| FR-233 | When the workspace creator removes a member from the workspace, the Harmony Api shall also remove that user's board memberships on every board in the workspace. | US2 |
| FR-234 | If removing a workspace member would leave a board in that workspace without an Admin, then the Harmony Api shall respond conflict (409) and remove nothing. The message gives the number of such boards and no board's name. | US2 |
| FR-240 | When a board member is removed, the Harmony Api shall answer that user's next request for the board according to their new access level. On a Workspace or Public board, a workspace member keeps Member access through FR-205. | US4 |
| FR-241 | When a board member's role changes, the Harmony Api shall apply the new role to that user's next request for the board. | US4 |
| FR-242 | When a user is removed from a workspace, the Harmony Api shall answer that user's next request for the workspace, or for any of its boards, according to their new access. | US4 |
| FR-243 | When a board's members or roles change, the next `GET api/Board/{id}/members` and `GET api/Cards/{id}/members` shall return the changed members and roles. | US4 |
| FR-250 | When the board page's load request (`POST api/Board/{id}/load`) gets 403 or 404, the Blazor client shall show the locked-board view with the response's message instead of the board. | US1 |
| FR-251 | When any core API request gets a non-2xx response whose body is empty or is not a result envelope, the Blazor client shall turn it into a failed result with a generic message, and the page shall keep working. | US1 |
| FR-252 | If the board-access check is given a board that does not exist, then it shall answer "no access" and not throw. | US1 |
| FR-260 | Each `resource` line of the matrix file shall state one required access. If a `resource` line states none or another value, or a line with another scope states one, then the matrix shall fail and name the line. | US1 |

### Acceptance scenarios

All scenarios run on the test host with the Api test command, unless they say otherwise.

- "Proven during verification, not committed" means the check is made locally once and recorded in the pull request.
- **"Responds as to a board Member"** means two things. For every row of the rule, the status is not 401, 403 or 404. For `POST api/Board/{id}/load` and `GET api/Cards/{id}`, the response body also equals the Board Member's body for the same request.
- **FR-201**
  - Given a fixture workspace, when the non-member sends `GET api/Workspace/{id}/members`, then the response is 404.
  - When the non-member sends `POST api/Workspace/{id}/members/add` with their own user ID, then the response is 404 and the workspace's members do not change.
  - With a random workspace ID, each request also gets 404 (FR-203).
- **FR-202** - Given a fixture with a Private board, when the non-member sends `POST api/Board/{id}/load`, or `PUT api/Cards/{id}/title` for its card, then each gets 404 and the card's title does not change. These are rows of the non-member rule (FR-217).
- **FR-203** - Given the owner's login and a random card ID, when `PUT api/Cards/{id}/title` is sent, then the response is 404 with the not-found body, not 500.
- **FR-204** - Given a fixture with a Public board, then each `read` row of the public-reader rule (Design, *Matrix rules*) responds as to a board Member.
- **FR-205**
  - Given a fixture with a Workspace board, then each `read` and `change` row of the workspace-insider rule responds as to a board Member. For example, `PUT api/Cards/{id}/move` to a list on the same board moves the card.
  - On a Public board in their workspace, the workspace insider's `PUT api/Cards/{id}/title` changes the title.
  - The explicit role wins: on the same Workspace board, a workspace member whose board role is Observer gets 403 for `PUT api/Cards/{id}/title`.
- **FR-206**
  - Given the owner is Admin of board A, and a card is on another user's Private board B, when the owner sends `PUT api/Cards/{id}/title` for B's card with `BoardId` = A in the body, then the response is 404 and the card is unchanged.
  - Given a Board Member of A sends `PUT api/Cards/{id}/title` for A's card with `BoardId` = B in the body, then the title changes, and the SignalR message held by the recording publisher names board A.
  - Given a Board Member of A who cannot see B, when they send `PUT api/Sprints/{id}/start` for a sprint on A with `BoardId` = B in the body, then the sprint starts.
- **FR-207**
  - Given the owner can change boards A and B, when they send `PUT api/Cards/{id}/move` for a card on A with a `ListId` on B, then the response is 404 and the card stays on A.
  - The same holds for an issue type, sprint or label from B.
  - The same holds for `PUT api/Board/{id}/movecardstosprint` with one card from B.
- **FR-208**
  - Given a source card the caller can change, and a target card on a Private board they cannot see, when they send `POST api/Cards/{id}/links`, then the response is 404 and contains neither the target card's title nor its board.
  - A target on a board where the caller is an Observer is linked.
- **FR-209**
  - Given a retrospective board whose parent board makes the caller an Observer, then `POST api/Board/{retrospective id}/load` is let in, and `POST api/Cards` on the retrospective board gets 403.
  - Given the caller has no access to the parent board, then `POST api/Board/{retrospective id}/load` gets 404.
  - Given the caller is Admin of the parent board, then `GET api/Board/{retrospective id}/members` is let in.
- **FR-210**
  - Given cards titled `needle` on a Private board the caller is not on and on a board they can see, when the caller sends `GET api/Search?term=needle`, and `POST api/Search/advanced` without a board, then only the visible board's card is returned.
  - Given `GET api/Cards/search` with the caller's own board, then cards on Private boards in the same workspace that the caller is not on are not returned.
  - Given `POST api/Search/advanced` or `GET api/Cards/search` with a board the caller cannot see, then the response is 404.
- **FR-211** - Given a workspace with a Workspace board, a Public board, and a Private board the workspace insider is not on, when the insider sends `GET api/Workspace/{id}` and `GET api/Workspace/{id}/boards`, then each returns the first two boards and not the Private one.
- **FR-212** - Given a workspace member who is not its creator, when they send `POST api/Board` for that workspace, then the board is created, and its member list holds only the caller, as Admin. The non-member gets 404 (FR-201).
- **FR-213**
  - Given a plain user, when they send `POST api/Workspace` with no `WorkspaceId`, then a workspace is created with the caller as creator and only member.
  - With a random `WorkspaceId`, the response is 404 and no workspace is created.
- **FR-214**
  - Given each refused row of the new rules, then the recording publisher holds no message from that request. The fixture's board, its items and its memberships are the same before and after the request. The plan picks a comparison that covers every table the rows touch.
  - Given `POST api/Files` sent by the Observer, then no new file appears under the Api's files folder.
  - Given the 409 scenarios of FR-225, FR-232 and FR-234, then the recording publisher holds no message from those requests.
- **FR-215**
  - Given the gRPC `UserCardService.AddUserCard` is called with no login, for a fixture's card and a plain user who is not in the workspace, then the call succeeds, and the user becomes a card member and a board Member, as today.
  - Spec #25's FR-104 (health checks) and FR-105 (gRPC) tests still pass.
- **FR-216** - Given the non-member's login and the trusted-client header set to `Harmony.Automations`, when they send `POST api/Cards/{id}/members` and `DELETE api/Links/{id}` for a fixture, then each gets 404.
- **FR-217** - Given the matrix file after this feature, when the Api test command runs, then:
  - no line carries `gap R-08`;
  - the non-member baseline is 0;
  - all 80 non-member rows are refused, with 404 because the fixtures are Private.
- **FR-220** - Given the Observer, when they send each `change` line's matrix request, then each gets 403 (the Observer rule). This includes `POST api/Comments`, `POST api/Files` and `PUT api/Cards/{id}/move`.
- **FR-221** - Given the public reader and a Public fixture, when they send each `change` line's matrix request, then each gets 403.
- **FR-222** - Given the Observer, then each `read` row of the Observer rule responds as to a board Member.
- **FR-223**
  - Given the Board Member, when they send `PUT api/Board/{id}/members/{userId}/status` to make themselves Admin, then the response is 403 and their role stays Member.
  - Given each of the Observer, the workspace insider on a Workspace fixture, and the public reader on a Public fixture, then each `board-admin` line's matrix request gets 403.
- **FR-224**
  - Given the owner (Admin) and a workspace member who is not on the board, when the owner adds them as Observer, then they are a board member with role Observer.
  - When the owner then changes their role to Member, the role is Member.
  - When the owner then removes them, they are no longer a board member.
  - Given a plain user who is not in the workspace, when the owner adds them, then the response is 403 and the user is neither a board member nor a workspace member.
- **FR-225**
  - Given a board whose only Admin is the owner, when the owner sends `PUT api/Board/{id}/members/{owner}/status` with role Member, or `DELETE api/Board/{id}/members/{owner}`, then each gets 409 and the owner stays Admin.
  - With a second Admin on the board, both requests succeed.
- **FR-226**
  - Given the Board Member, when they add the Observer to a card, then the Observer is a card member.
  - When the Board Member adds a workspace member who has no access level on the Private board, then the response is 403, and that user is neither a card member nor a board member.
  - Given the owner (Admin), the same request adds the user to the card and to the board as Member.
  - Given the owner and a plain user who is not in the workspace, then the response is 403.
- **FR-227**
  - Given a comment written by the Board Member, when the owner (Admin) edits or deletes it, then the response is 403 and the comment is unchanged.
  - When the Board Member is made an Observer and then edits their own comment, the response is 403 (FR-220).
  - When the Board Member has been removed from a Private board and then edits their own comment, the response is 404.
- **FR-230** - Given a workspace member who is not its creator, then each `workspace-creator` line's matrix request gets 403 (the workspace-member rule).
- **FR-231** - Given the owner (creator), when they add a workspace member, remove one, rename the workspace, change its status, and edit its description through `POST api/Workspace`, then each change is stored.
- **FR-232** - Given the owner, when they send `POST api/Workspace/{id}/members/remove` with their own user ID, then the response is 409 and they stay a member.
- **FR-233** - Given a workspace member who is an Observer on one Private board and a Member on another, when the creator removes them from the workspace, then:
  - they are a member of neither board;
  - their next `POST api/Board/{id}/load` for either board gets 404.
- **FR-234** - Given a workspace member who is the only Admin of a board in the workspace, when the creator removes them from the workspace, then:
  - the response is 409;
  - its message says "1 board" and names none;
  - the user keeps all memberships.
- **FR-240**
  - Given the Board Member has loaded a Private board, when the owner removes them, then their next `POST api/Board/{id}/load` in the same minute gets 404.
  - On a Workspace board, a removed board member who is still a workspace member keeps Member access: their next change request is let in.
- **FR-241** - Given the Board Member has changed a card title, when the owner makes them an Observer, then their next change request gets 403.
- **FR-242** - Given a workspace insider has loaded a Workspace board, when the creator removes them from the workspace, then their next load gets 404.
- **FR-243** - Given `GET api/Board/{id}/members` and `GET api/Cards/{id}/members` were each read once, when the owner adds a workspace member to the board and changes another member's role, then the next read of each shows both changes.
- **FR-250** - Proven during verification, not committed (the client has no test project). In the smoke run:
  - a user opens the URL of a Private board they are not on and sees the locked-board view with the not-found message;
  - an Observer opens their board normally.
- **FR-251** - Proven during verification, not committed. In the smoke run:
  - stop the Harmony Api from the Aspire dashboard, then open a card in the client, which still runs. The gateway answers with an error that has no result envelope. A snackbar shows the generic message, and the page keeps working.
  - a 403 from FR-220 shows the forbidden message in a snackbar.
- **FR-252** - Given the integration test command, the test `BoardServiceAccessTests.HasUserAccessToBoard_UnknownBoard_Throws_KnownIssue` changes on purpose to expect "no access" on both providers. It is renamed without `_KnownIssue`, and also carries FR-252 (intent, constraints; roadmap, known defects).
- **FR-260** - Proven during verification, not committed. Given one `resource` line's required access removed locally, or changed to `write`, then the matrix fails and names the line.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-201 | Security | After this feature, these are the only ways in, apart from internal calls (FR-215, until R-09). The overview records this list. <br>**Board access:** <br>- by creating the board (Admin, FR-212); <br>- by being added by a board Admin, only from among the workspace's members (FR-224, FR-226); <br>- by being a workspace member, for a Workspace or Public board (FR-205); <br>- as a public reader, read only, for a Public board. <br>**Workspace membership:** <br>- by creating the workspace (FR-213); <br>- by being added by its creator (FR-231). |
| NFR-202 | Security | **Fail closed.** Every request type that a `resource` endpoint sends to the application layer declares its required access and its declared IDs. A test fails and names any request type that a controller action sends without a declaration, unless it is on a list of `self`, `public` and `administration` requests kept next to the test. A new endpoint is therefore closed until its access is declared, as the login-required default works for logins (ADR 2026-11-27). |
| NFR-203 | Performance | Checking access adds at most 3 database queries to a request with one declared ID, plus at most 1 for each further declared ID. A test proves it by counting the database commands sent for: <br>- `POST api/Board/{id}/load`; <br>- `PUT api/CheckListItems/{id}/checked`, the longest chain to the owning board; <br>- `PUT api/Board/{id}/movecardstosprint` with two cards. <br>Any access answer remembered between requests is cleared when board or workspace members or roles change. With `CacheProvider=Redis`, that also holds across several Api instances (Flagged concern 15). |
| NFR-204 | Tests | The Api test command finishes in at most 8 minutes on `ubuntu-latest`, with the new rules' rows added (Flagged concern 9). |
| NFR-205 | Error contract | Refusals are result envelopes with `Succeeded` false. The 401 bodies and the permission 403 body stay as spec #25 NFR-106 states. <br>- **Not-found body (404):** `Messages` `["The requested item was not found."]`, `Code` `NotFound`. <br>- **Forbidden body (403):** `Messages` `["You are not authorized to access this resource."]`, the text of today's forbidden handler, and `Code` `UnauthorisedAccess`. <br>- **"Ask the workspace creator" body (403, FR-224, FR-226):** `Messages` `["Only the workspace creator can add new people to this workspace."]`, `Code` `UnauthorisedAccess`. FR-226's case of a workspace member added by a non-Admin uses `["Only a board Admin can add new people to this board."]`. <br>- **Conflict body (409):** `Messages` names the rule, for example `["A board must keep at least one Admin."]`, and `Code` `Conflict`. <br>`NotFound` and `Conflict` are new `ResultCode` values. Messages go through the localizer as today. Tests run in the default culture and assert the English text of each body once. R-24 owns any later change to the shape (Flagged concern 4). |
| NFR-206 | Observability | Each hidden or forbidden refusal writes one log entry at Information level. It holds the user ID, the request type, the kind and ID of the resource named, the required access and the status. It holds no email, name or content. One Api test asserts the entry for one refusal. |
| NFR-207 | Compatibility | **Smoke run.** It reaches `Distributed application started`, and `https://localhost:7108/healthz/ready` returns 200. Then, through the client at https://localhost:7096: <br>- a board Member opens a Kanban board, moves a card and adds a comment; on a Scrum board they start and complete a sprint; <br>- a second user, made Observer on that board, opens it and sees its cards; moving a card shows a refusal message, and the page keeps working; <br>- a user outside the workspace opens a Public board's URL, sees it, and gets a refusal message on a change; <br>- a user who is not on a Private board opens its URL and sees the locked-board view (FR-250). <br>Over the run, the Aspire dashboard shows no gRPC call from Automations or Notifications to Harmony Api that ends in an error status. The result is recorded in the pull request. |
| NFR-208 | Build | `dotnet build Harmony.slnx` reports 0 errors and no more than 585 code warnings (`WARNING_BASELINE`). `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` exits 0. |
| NFR-209 | Tests | The test command, the integration test command and the Api test command pass. No test is skipped, and none is deleted to make a run pass. These existing tests change on purpose: <br>- the 80 non-member `_KnownIssue` rows become refused rows (spec #22 FR-041); <br>- `HasUserAccessToBoard_UnknownBoard_Throws_KnownIssue` expects "no access" (FR-252); <br>- matrix lines gain their required access (FR-260). <br>Any other change to an existing test is a deviation recorded in `plan.md`. |
| NFR-210 | Documentation | Updated with this feature. <br>**In this repository's pull request:** <br>- **`docs/architecture/overview.md`**: the authorization section gains the membership rules, the access-level order and NFR-201's list. The Known issue "All 80 resource endpoints let a logged-in user who is not a member act..." is replaced. The R-03 known defect for an unknown board is removed. The internal-call exception and Flagged concerns 7, 8 and 15 are recorded. <br>- **`docs/roadmap.md`**: R-08 status and notes; the known-defect line for the unknown board; R-24's note that R-08 has set 404, 403 and 409 (Flagged concern 4); R-10's and R-30's notes that board access now means the access level; new items accepted from Flagged concerns 6 to 8 and 12. <br>- **The new ADR** (Flagged concern 3). <br>- **`AGENTS.md`**: the Api test command's filter note names this spec's rule IDs. <br>- **The matrix legend.** <br>**In `c:\repos\harmony-docs` (GitBook), in a separate pull request (Flagged concern 10):** <br>- `guide/boards/members.md`: board visibility (Private, Workspace, Public); the three roles and what each may do; that only Admins share, and only with workspace members; that a board keeps at least one Admin; <br>- `guide/workspaces/members.md`: the hint "You need to be a workspace **admin**" becomes the workspace creator; only the creator brings new people in; removing a member also removes them from the workspace's boards; the creator cannot be removed; <br>- `guide/boards/cards/assign-members.md`: replace "This will add them to the workspace/board as well" with the FR-226 rules; <br>- `guide/kanban.md`, `guide/scrum/create.md`: any workspace member can create a board, and its creator becomes its Admin; <br>- `overview/features.md` (Member features): board roles and read-only Observers. |

## Design

The decision behind this design is recorded in [ADR 2026-11-30-board-and-workspace-membership-authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md) (accepted; Flagged concern 3). It extends [ADR 2026-11-27-api-authorization-model](../../adr/2026-11-27-api-authorization-model.md), filling in its rule 4 ("the server decides whose data it is") and rule 5 ("membership refusals use 403 or 404").

### Components affected

See the [overview](../../architecture/overview.md).

- **Harmony.Application:**
  - **One authorization step in the request pipeline** (a MediatR pipeline behaviour; none exists today). It runs before each handler. It finds the owning board or workspace from the request's declared IDs (FR-206), finds the caller's access level (Definitions), and refuses as hidden or forbidden (FR-201 to FR-223, FR-230). After a refusal, the handler does not run (FR-214).
  - **Requests declare what they need** (NFR-202): the kind of resource each declared ID names, and the required access, which is the same value as on the matrix line. A request that names more than one board item declares each one, and the step checks that they share the owning board (FR-207, FR-208).
  - **What the step skips:**
    - It skips internal calls (FR-215). It recognizes them from the endpoint being served, never from a header (FR-216).
    - It checks a request that a handler sends internally as part of the outer request, not again. For example, `CompleteSprint` sends move commands, and `LoadCard` sends the issue-type and list reads.
  - **Handlers keep the business rules that depend on stored data:** the workspace-membership condition when adding (FR-224, FR-226), the last Admin (FR-225), the comment author (FR-227), the creator's own membership and the cascade (FR-232 to FR-234), and filtering search and board lists (FR-210, FR-211). For an internal call, `AddUserCard` keeps today's behaviour (FR-215).
  - **Adding a board member no longer adds a workspace member.** Today `AddUserBoard` sends the workspace "add member" request.
- **Harmony.Infrastructure:**
  - **Owning-board resolution** for every board-item kind, including backlog cards. Today a checklist on a backlog card resolves to no board.
  - **Access-level lookup** for the step. The existing board-access check keeps its visibility-only rule for the gRPC method, which Notifications uses. The two board reads that use it today move to the step. An unknown board answers "no access" (FR-252).
  - **The database search** applies the boards it is given. Today it ignores them (FR-210).
  - **Workspace member removal** also removes the user's board memberships in that workspace (FR-233). Card assignments are left as they are, as when a board member is removed today (Open questions, Q15).
- **Caching:** any remembered access answer and the board member lists are cleared when board or workspace members or roles change (FR-240 to FR-243, NFR-203). No endpoint changes a board's visibility today (read from the matrix on 2026-11-30, and `POST api/Board` only creates). A later item that adds one must clear the same entries, and the ADR says so.
- **Harmony Api:** maps a refusal to 404, 403 or 409 with the bodies of NFR-205, and logs it (NFR-206). Every other result is returned as today. The gRPC services are not changed.
- **Harmony.Shared:** `ResultCode` gains `NotFound` and `Conflict`.
- **Blazor client:**
  - `ResultExtensions` handles non-2xx responses whose body is not a result envelope (FR-251).
  - The board page shows the locked-board view for 403 and 404 (FR-250).
  - The sprint, card and checklist requests need no change: they still send `BoardId`, which the Api now ignores (FR-206).
  - The share and card-member dialogs already search workspace users.
- **Api tests:** the matrix gains the required-access value (FR-260), Workspace and Public fixtures, the harness users and the new rules (Design, *Matrix rules*). The other FRs get their own tests.
- **Infrastructure integration tests:** the unknown-board test (FR-252), and the cascade and access-level lookups on both providers.
- **Not changed:**
  - the gateway, Automations, Notifications, SignalR and SourceControl;
  - the gRPC contracts and the data model;
  - what an inactive workspace allows;
  - `GET api/Board/userboards`, which already lists only boards the caller can see through a membership.

### Required access per line

Read from the matrix and the code on 2026-11-30. The plan records the exact numbers.

| Required access | Who is let in | Lines |
|---|---|---|
| `workspace-member` | members of the workspace | 6: <br>- `GET api/Workspace/{id}`, `/boards`, `/info`, `/members` and `/members/search`; <br>- `POST api/Board`, which creates a board in the workspace named in the body. It is create-only. |
| `workspace-creator` | the workspace creator | 5: <br>- `POST api/Workspace`: its matrix request names the fixture's workspace, so it is an edit. Creating with no ID is open to any logged-in user (FR-213) and is tested on its own. <br>- `/members/add`, `/members/remove`, `/rename` and `/status`. |
| `board-admin` | board Admins | 3: `POST`, `DELETE` and `PUT .../status` on `api/Board/{id}/members`. |
| `read` | anyone who can see the board | 23: <br>- the `GET` lines on boards, cards, comments and sprints, including `GET api/Cards/search` (its `boardId` query value is the declared ID); <br>- `POST api/Board/{id}/load`; <br>- `POST api/Search/advanced`. Its declared board is optional: without one, the search covers the caller's visible boards (FR-210). |
| `change` | Admins and Members | 43: every other `resource` line. This includes archiving lists and cards, and deleting checklists, labels and links, as Members can today. |

`GET api/Search`, `GET api/Search/advanced` (which lists the caller's own boards) and `GET api/Board/userboards` stay `self`. FR-210 filters the first one's results.

### Matrix rules

Each rule is a check applied to some lines with one harness user and one fixture visibility.

- Each row is one test result, named with the rule, method and route (spec #22 FR-014).
- Refused rows also run the owner request, so a broken request is reported as inconclusive, never as refused.

| Rule | User | Fixture | Lines | Expected | Proves |
|---|---|---|---|---|---|
| Non-member (spec #22 FR-030) | non-member | Private | all 80 `resource` lines | 404 | FR-201, FR-202, FR-217 |
| Observer | Observer | Private | `read`, `change`, `board-admin` (69) | `read` responds as to a Member; the others 403 | FR-220, FR-222, FR-223 |
| Public reader | public reader | Public | `read`, `change`, `board-admin` (69) | `read` responds as to a Member; the others 403 | FR-204, FR-221, FR-223 |
| Workspace insider | workspace insider | Workspace | `read`, `change`, `board-admin` (69) | `read` and `change` respond as to a Member; `board-admin` 403 | FR-205, FR-223 |
| Board Member | Board Member | Private | `change`, `board-admin` (46) | `change` let in; `board-admin` 403 | FR-223 |
| Workspace member | workspace insider | Private | `workspace-member`, `workspace-creator` (11) | `workspace-member` let in; `workspace-creator` 403 | FR-212, FR-230 |

- "Let in" keeps spec #22's meaning: any status other than 401, 403 or 404.
- Each row carries its rule's requirement tags.
- The non-member rule's baseline is 0.
- The new rules allow no known-gap marks and have no baseline, because a gap there would be a role that ships unenforced.
- The new rules add 264 rows.

### API contract

| Endpoint group | Before | After |
|---|---|---|
| The 80 `resource` endpoints, when the caller cannot see the item or a declared ID names nothing | 200, or 200 with `Succeeded` false, or 500 | 404, not-found body |
| The same, when the caller can see the item but their access level does not allow the request | 200 | 403, forbidden body |
| `api/Board/{id}/members` (add, remove, role) | anyone, adding anyone | Admin only, adding workspace members only; 409 for the last Admin |
| `POST api/Cards/{id}/members` | auto-adds anyone to the board and lets them in | FR-226 |
| Workspace management and `POST api/Workspace` with an ID | anyone | creator only; 409 when removing the creator or a board's last Admin; an unknown ID gets 404 instead of a new workspace |
| `POST api/Workspace/{id}/members/remove` | removes the workspace membership only | also removes the user's board memberships in that workspace |
| `GET api/Search`, `POST api/Search/advanced`, `GET api/Cards/search` | cards from every board | cards from boards the caller can see |
| `GET api/Workspace/{id}`, `GET api/Workspace/{id}/boards` | all boards, Private ones included | boards the caller can see |
| A `BoardId` or `WorkspaceId` in the body or query, on requests that name a board item and on `api/Board/{id}` routes | used and trusted | ignored; the owning board or the route decides (FR-206) |
| Editing or deleting someone else's comment | 200 with `Succeeded` false | 403 |
| The six gRPC services | open | unchanged (FR-215) |

- **Versioning:** none. The client changes in the same pull request. It keeps sending `BoardId`, which is now ignored, so the intent's "stop accepting a board from the body" holds without a client change.
- **Unknown IDs:** a declared ID that names nothing gets 404 instead of a 500 from a null reference. R-24 owns unknown IDs that are not declared.

### Data model

No schema change and no migration. Board roles, board visibility, workspace membership and `Workspace.UserId` already exist. The only change to stored data comes from behaviour: FR-233 deletes board memberships when a workspace member is removed.

### Events and integrations

- **Broker:**
  - A refused request publishes nothing (FR-214).
  - FR-233's cascade publishes today's single workspace-removal email, not one email per board (Open questions, Q12).
  - SignalR messages name the owning board, so a change can no longer be pushed into another board's group.
- **gRPC:** no contract or behaviour change (FR-215). The only exception is that `BoardService.HasUserAccessToBoard` answers "no access" for an unknown board instead of failing (FR-252).
- **Gateway:** no change. It forwards `/core/...` unchanged, so the same rules apply through `https://localhost:7108/core/...`.

### UX notes

- **Locked board:** opening a board you cannot see shows today's lock view (`UnauthorisedView`) with the not-found message, without saying whether the board exists.
- **Read-only users:** Observers and public readers still see the edit controls. A refused change shows the forbidden message in a snackbar, and the page keeps working (FR-251). Hiding controls by role is out of scope (intent; Flagged concern 12).
- **Share dialog:** unchanged. A Member who tries to add, remove or change a role gets the forbidden message. An Admin who picks someone outside the workspace gets "Only the workspace creator can add new people to this workspace."
- **Card members dialog:** it already searches the workspace's users. A Member who picks a workspace member who is not on the board gets "Only a board Admin can add new people to this board."
- **Conflicts:** the last-Admin, creator and cascade messages appear as snackbars.

## Standards and policies applied

- **No `dotnet-instructions` standard is installed** (AGENTS.md), and no security, data-classification or UX policy skill is available in this session. The spec follows the ADRs, specs #22 and #25, and the surrounding code.
- **[ADR 2026-11-27-api-authorization-model](../../adr/2026-11-27-api-authorization-model.md):**
  - rule 4 (the server decides whose data it is) becomes FR-206 for boards;
  - rule 5 (membership refusals use 403 or 404) becomes the hidden and forbidden split (decided by chsakell, 2026-11-30);
  - its fail-closed default becomes NFR-202.
- **Roadmap R-08:**
  - a MediatR authorization behaviour;
  - the board resolved on the server;
  - members managed by Admins, and Observers read-only;
  - the cache cleared;
  - the GitBook page `guide/boards/members.md` updated.
- **[Spec #22](../22-api-authorization-matrix/spec.md):** row outcomes and the non-member rule. A refusal is a status code, never 200 with `Succeeded` false. FR-041 turns each known-gap row into a refused row.
- **[Spec #25](../25-authenticated-by-default-api/spec.md):**
  - requirement numbering per spec;
  - the 401 bodies and the permission 403 body (NFR-106);
  - the gRPC services stay anonymous (FR-105).
- **[Testing strategy ADR](../../adr/2026-11-26-testing-strategy.md) and [traceability ADR](../../adr/2026-11-26-test-traceability-tags.md):** no skipped tests; the `_KnownIssue` tests change on purpose; every new test carries a `Requirement` tag.
- **[Microservices ADR](../../adr/2026-11-25-microservices-grpc-and-rabbitmq.md):** gRPC stays the internal path and is unchanged (FR-215).
- **AGENTS.md:** the warning baseline, the format rule, all three test commands, and "fix the code, not the test" (NFR-208, NFR-209).
- **User instruction (chsakell, 2026-11-30):** any change that affects the documentation also updates `harmony-docs` (NFR-210).

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | The intent says "only board members with the Member or Admin role can change a board". This spec also lets workspace members without a board role change Workspace and Public boards in their workspace (FR-205), so existing teams keep working after the upgrade. A consequence: removing such a person from the board does not stop their Member access while they stay in the workspace (FR-240). | chsakell (product owner) | Decided by chsakell, 2026-11-30, for Workspace boards. Extended to Public boards in this spec; confirmed (chsakell, 2026-11-30, with `sdlc:spec-approved`). |
| 2 | Internal calls stay unchecked until R-09. The gRPC `AddUserCard` can still add any user to any card and board as a Member. The gRPC read methods return any board, card or user. Anyone who reaches the Api's own port can call them (spec #25, Flagged concern 3). | chsakell (tech lead) | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): accept as the intent's constraint, record it in the overview, and let R-09 close it. |
| 3 | No ADR records the lasting model this spec sets up. R-10 (SignalR and Automations board checks) and R-30 (mentions) will build on it. It covers: <br>- the authorization step and server-resolved owning boards; <br>- the access-level order and the hidden and forbidden split; <br>- fail-closed declarations; <br>- the internal-call exception. | chsakell (tech lead) | Written: [ADR 2026-11-30-board-and-workspace-membership-authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md), linked from Design. Accepted: the ADR is `status: accepted` (chsakell, 2026-11-30). |
| 4 | **Contract change:** <br>- this feature sets 404, 403 and 409 before R-24; <br>- it ignores body board IDs instead of rejecting a mismatch; <br>- it adds two `ResultCode` values. <br>R-24 may later reject mismatches with 400, and must keep these refusal codes. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): accept, and update R-24's note in this PR. The roadmap already says "whichever lands first sets the status codes". |
| 5 | FR-234 refuses to remove a workspace member who is a board's last Admin. The alternative is to make the workspace creator Admin of those boards. That avoids boards with no Admin, but it gives the creator Private boards they were never on. | chsakell (product owner) | Accepted as assumed (chsakell, 2026-11-30, with `sdlc:spec-approved`): refuse with 409, giving the number of boards and no board names. |
| 6 | Existing installations may have boards with no Admin, for example where an Admin removed themselves. After the upgrade, nobody can manage those boards' members. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): <br>- an upgrade note in the PR, with a query that finds such boards; <br>- no automatic fix; <br>- a roadmap item if real installations need one. |
| 7 | Two endpoints list every user of the server: `GET api/Board/{id}/members/search`, and `GET api/Workspace/{id}/members` with `membersOnly=false`. Public readers on a Public board can use the first one. This was already open before: any user could call it on their own board. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): out of scope; record it in the overview, and add a roadmap item, "limit the user directory". |
| 8 | A workspace's **Public** switch is stored and shown in the create dialog, but nothing enforces it and no page documents it. This spec does not enforce it either. | chsakell (product owner) | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): leave it unenforced, and add a roadmap item to define it or remove it. |
| 9 | The new rules add 264 matrix rows, each with its own fixture. Spec #22 NFR-001 allows the Api test command 5 minutes; NFR-204 allows 8. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): accept 8 minutes, and amend spec #22 NFR-001 in this PR with a dated note. To stay lower, the plan may share fixtures between rows that change nothing. |
| 10 | `harmony-docs` is a separate repository (`chsakell/harmony-docs`, GitBook Git Sync). Merging to its `main` publishes the live site, so it cannot merge with this PR. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): open the docs PR alongside this one, link the two, and merge the docs when the Harmony release ships. |
| 11 | Reverting this feature does not bring back the board memberships that FR-233 removed while it was live. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): accept, and say so in the rollback notes. |
| 12 | Observers and public readers still see every edit control, and refusals appear only as snackbars. | chsakell (product owner) | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): accept as the intent's out-of-scope item, and add a roadmap item for a role-aware client. |
| 13 | The intent's constraint "prove every change with a failing matrix row first" fits only part of the spec. <br>- **Matrix rows:** FR-201 to FR-205, FR-217, FR-220 to FR-223 and FR-230. <br>- **Separate tests:** the other FRs are Api, integration or smoke tests. <br>- **Verification only:** FR-250, FR-251 and FR-260. | chsakell | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): each committed requirement gets a failing test before its code. The plan orders tasks that way and lists the verification-only checks for the PR. |
| 14 | Behaviour this spec adds beyond the intent's wording, which the product owner should confirm as scope: <br>- the workspace cascade (FR-233); <br>- adding people only from the workspace (FR-224, FR-226); <br>- filtered board lists (FR-211); <br>- 403 for comment edits (FR-227); <br>- 404 instead of creating a workspace for an unknown ID (FR-213); <br>- two `ResultCode` values and the refusal log (NFR-205, NFR-206); <br>- the matrix's required-access value (FR-260). <br>The intent's "changing a board's visibility takes effect on the next request" has no requirement, because no endpoint changes visibility (Design, *Caching*). | chsakell (product owner) | FR-224, FR-226 and FR-233 were decided by chsakell, 2026-11-30. The rest: accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`), as necessary to meet the intent's outcomes. |
| 15 | With the in-memory cache (`CacheProvider` other than Redis) and more than one Api instance, clearing a remembered access answer on one instance leaves the others stale. FR-240 to FR-242 would then not hold. | chsakell (tech lead) | Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`): the plan either does not remember access answers between requests or clears them through the configured cache. The overview states that several Api instances need Redis. |

**Before approval:**

- The ADR of concern 3 must be accepted.
- The product owner and the tech lead record a decision on each open row. Accepting a proposal is a decision.
- This is a high-risk change (`sdlc:high-risk`): the tech lead approves this gate.

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| Q1. One pipeline step for every request, or a check in each handler? | **One pipeline step** (Design), with requests that declare their access (NFR-202). <br>Evidence: <br>- roadmap R-08 asks for a MediatR authorization behaviour; <br>- there are 80 handlers, and only two check access today; <br>- no pipeline behaviour exists yet. <br>Two limits come from the code: one gRPC method (`AddUserCard`) goes through MediatR with no user (FR-215), and some handlers send other requests (Design). Business rules that need stored data stay in the handlers. | chsakell, ADR (Flagged concern 3) |
| Q2. Who may create a board in a workspace, and who may create a workspace? | **Assumed:** <br>- any workspace member creates a board and becomes its Admin (FR-212); <br>- any logged-in user creates a workspace and becomes its creator (FR-213), as today. <br>The intent limits only the *management* of a workspace to its creator. | chsakell, at spec review |
| Q3. 403 or 404 for a non-member? | **404 when the caller cannot see the item, 403 when they can see it but may not do this.** Decided by chsakell, 2026-11-30. | chsakell, 2026-11-30 |
| Q4. May the last board Admin leave or be demoted? Who is the first Admin? | The board's creator is the first Admin, as today (`CreateBoardCommandHandler`). **Assumed:** the last Admin can be neither removed nor demoted (409, FR-225). | chsakell, at spec review |
| Q5. What must card search and advanced search return? | **Only cards from boards the caller can see** (FR-210). Evidence: the database search ignores the boards it is given, so today `GET api/Search` and `POST api/Search/advanced` return cards from every board. | chsakell, at spec review |
| Q6. How do internal calls without a user pass the checks until R-09? | **The step skips internal calls, and they keep today's behaviour** (FR-215). They are recognized from the served endpoint, not from the header. No REST call from another service reaches the Api (read on 2026-11-30), and the trusted-client header grants nothing on REST (FR-216). | chsakell (Flagged concern 2) |
| Q7 (new). What may a workspace member without a board role do on a Workspace board? | **Act as a Member** (FR-205). Decided by chsakell, 2026-11-30. This spec extends the answer to Public boards in their workspace (Flagged concern 1). | chsakell, 2026-11-30 |
| Q8 (new). May a card member be auto-added to the board? | **Only by a board Admin, and only from the workspace's members** (FR-226). Decided by chsakell, 2026-11-30. | chsakell, 2026-11-30 |
| Q9 (new). Does removal from a workspace also remove board memberships? | **Yes** (FR-233). Decided by chsakell, 2026-11-30. | chsakell, 2026-11-30 |
| Q10 (new). What happens when removing a workspace member who is a board's last Admin? | **Assumed:** refuse with 409 (FR-234, Flagged concern 5). | chsakell, at spec review |
| Q11 (new). May a Member or Observer leave a board on their own? | **Assumed: no new action.** Only Admins remove members, and an Admin may remove themselves unless they are the last one. The client has no "leave" action. | chsakell, at spec review |
| Q12 (new). Does the workspace cascade (FR-233) send board-removal emails? | **Assumed: no.** Only today's single workspace-removal email is sent. | chsakell, at spec review |
| Q13 (new). How does the matrix file show the required access and the new rules? | Carried forward: the column format is chosen in the plan. FR-260 and Design, *Matrix rules*, fix the content. | chsakell, in the plan |
| Q14 (new). May a board Admin add someone from outside the workspace? | **No:** only workspace members can be added, and only the creator brings people into the workspace (FR-224, FR-226). Decided by chsakell, 2026-11-30. | chsakell, 2026-11-30 |
| Q15 (new). Does the workspace cascade also remove the user's card assignments? | **Assumed: no.** This matches removing a board member today. A removed user who cannot see the board no longer sees the assignment. | chsakell, at spec review |

## Out of scope

- Workspace roles stored in the data (intent), and enforcing the workspace's Public switch (Flagged concern 8).
- Authentication between services and on the gRPC services, and the trusted-client header itself (R-09).
- Logins and board checks on Automations, SourceControl and SignalR (R-10). The SignalR hub still adds any connection to any board group.
- Downloading files from the public files folder (R-13).
- These parts of the error contract (R-24):
  - the shape of other error responses and validation;
  - route-versus-body mismatches outside FR-206;
  - 404 for unknown IDs that a request does not declare.
- Hiding controls in the client by role (intent; Flagged concern 12).
- Limiting the user directory (Flagged concern 7).
- Letting a board Admin delete other people's comments, and giving the workspace creator rights on boards they are not on.
- Changing what an inactive workspace allows.
- Changing a board's visibility after it is created. No endpoint does this today.

## Rollout

1. **Two pull requests.**
   - This repository's PR changes the Api, application, infrastructure, client, tests and docs together.
   - The `harmony-docs` PR changes the GitBook pages (NFR-210) and merges when the release ships (Flagged concern 10).
2. **No feature flag and no migration.** The roles, the visibility and the creator already exist.
3. **Upgrade notes** in the PR description, for self-hosters:
   - non-members get 404, and Observers and public readers get 403 on changes;
   - workspace members still change Workspace boards, and now also Public boards in their workspace;
   - only board Admins manage board members, and only from the workspace's members;
   - only the workspace creator manages a workspace and brings people into it;
   - removing a workspace member also removes them from its boards;
   - search returns only boards you can see;
   - API scripts must expect 403, 404 and 409, and body `BoardId` values are now ignored;
   - a query finds boards with no Admin (Flagged concern 6);
   - several Api instances need `CacheProvider=Redis` (Flagged concern 15).
4. **Rollback:** revert the PR, and the docs PR if it was merged. Board memberships that FR-233 removed while the feature was live are not restored (Flagged concern 11).
