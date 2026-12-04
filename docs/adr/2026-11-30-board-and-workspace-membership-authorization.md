---
title: Board and workspace access is checked in one request-pipeline step, on resources the server resolves, with 404 for what the caller cannot see
status: accepted         # proposed | accepted | rejected | superseded | deprecated
date: 2026-11-30
deciders: chsakell
work-item: "#27"
supersedes:
superseded-by:
---

# Board and workspace access is checked in one request-pipeline step, on resources the server resolves, with 404 for what the caller cannot see

## Context

Since #25 every core API endpoint needs a login ([ADR 2026-11-27-api-authorization-model](2026-11-27-api-authorization-model.md)), but a logged-in user can still use any workspace or board whose ID they know. The R-04 matrix records 80 such endpoints. Board roles (Admin, Member, Observer) and board visibility (Private, Workspace, Public) are stored, and nothing enforces them ([intent #27](../features/27-board-card-workspace-authorization/intent.md), [spec #27](../features/27-board-card-workspace-authorization/spec.md)).

The forces:

- **The earlier ADR leaves two rules to fill in:** rule 4 ("the server decides whose data it is") and rule 5 ("membership refusals added by R-08 use 403 or 404").
- **Many entry points, one shape.**
  - The 80 endpoints map to about 70 request handlers. Each one checks only that a login exists.
  - Only two handlers check board access.
  - No step runs in the request pipeline before the handlers.
- **The client names the board.**
  - About 25 commands carry a `BoardId` or `WorkspaceId` that the caller chooses, and the handlers trust it. The real board sits behind the card, list, sprint or checklist the request names.
  - A card reaches its board through its list, or through its issue type for a backlog card. A retrospective board takes its access from its parent board.
- **Internal calls have no user.** The six gRPC services are explicitly anonymous until R-09. One of their methods, `AddUserCard`, sends a command through the request dispatcher. The `harmony-trusted-client` header can be sent by anyone.
- **The access answer is cached for five minutes,** so a removed member keeps access.
- **Later items build on this:**
  - R-10 adds board checks to SignalR and Automations;
  - R-24 sets the error contract;
  - R-30 limits mentions to board members.

No `dotnet-instructions` standard is installed, so nothing here departs from one.

## Decision

Board and workspace access is enforced by **one authorization step in the request dispatcher's pipeline**, which runs before every handler:

*Note (2026-12-04, #46):* the dispatcher was MediatR when this was decided and is now Mediator ([2026-12-04 ADR](2026-12-04-source-generated-mapping-and-dispatch.md)). The wording names the dispatcher, not the library; the decision is unchanged.

1. **Requests declare what they need.** Every request type that a resource endpoint sends declares:
   - its **declared IDs**, meaning which of its IDs names a workspace, a board or a board item, and of which kind;
   - its **required access**: `read`, `change`, `board-admin`, `workspace-member` or `workspace-creator`.

   A test fails for any request type sent by a controller action that declares nothing and is not on the reviewed list of `self`, `public` and `administration` requests. This is fail-closed, as the login-required default is for logins.
2. **The server resolves the owning board.**
   - The step works out the board or workspace from the stored data of the declared resource.
   - It ignores any board or workspace ID that the body or query string carries.
   - All declared board items in one request must belong to the same board. A link's target only needs to be on a board the caller can see.
3. **One access-level order.**
   - A board member has their role.
   - Otherwise, on a Workspace or Public board, a workspace member counts as Member.
   - Otherwise, on a Public board, a logged-in user is a public reader.
   - Anyone else has no access.

   Admins and Members change. Observers and public readers read. Only Admins manage board members, and only from the workspace's members. Only the workspace's creator manages the workspace. A retrospective board uses its parent board.
4. **Status codes.**
   - **404 (hidden)** when the caller cannot see the resource, when a declared ID names nothing, or when a second item is on another board. These cases are not told apart.
   - **403 (forbidden)** when the caller can see the resource but their access level does not allow the request.
   - **409 (conflict)** when an allowed request would break a stored-data rule, for example by leaving a board without an Admin.
   - Each refusal body is a result envelope with a `ResultCode` (`NotFound`, `UnauthorisedAccess` or `Conflict`). The handler does not run, and nothing is stored or published.
5. **Rules that need stored data stay in the handlers:** the last Admin, the comment author, the creator's own membership, and filtering search results and board lists. The step checks access. It does not do the handlers' business logic.
6. **Internal calls are recognized by the endpoint, never by a header.** Requests served by the gRPC services skip the step and keep today's behaviour until R-09. A request that a handler sends internally is authorized as part of the outer request. The trusted-client header grants nothing.
7. **Access answers are fresh.** Any access answer remembered between requests is cleared when members or roles change. With more than one Api instance, the clearing goes through the shared Redis cache. Any later endpoint that changes a board's visibility must clear the same entries.

## Alternatives considered

| Option | Pros | Cons | Why not chosen |
|---|---|---|---|
| A check written into each handler | Explicit where the data is loaded; no new mechanism | About 70 copies of the same logic. A new handler ships open unless someone remembers the check, which is how the 80 gaps arose. Nested sends and gRPC need case-by-case handling. | Fails open and does not scale. |
| ASP.NET Core resource-based authorization in controllers or filters (`IAuthorizationService`, a policy per required access) | The framework's own model; it runs before model binding results are used | Many endpoints carry the deciding ID in the body. A filter would bind and resolve the body a second time. It does not cover MediatR requests sent from other entry points. | The decision belongs where the bound request already exists. The pipeline step sees exactly what the handler gets. |
| EF Core global query filters by the current user | Reads can never return foreign rows | Filters only reads. Changes still need checks. Cannot tell 403 from 404. Breaks internal calls and the seeders, which have no user. Board visibility needs joins across three tables in every query. | Covers only half of the problem, and hides refusals as empty results. |
| Trust the body `BoardId` after checking it against the resource | Smaller change to the handlers | Every handler must compare the two IDs correctly. A missed comparison is a cross-board write. | The resolved board is always right, and the body ID adds nothing. |
| 403 for every refusal | Simple for callers | Confirms to anyone that a Private board or workspace ID exists | Leaks existence. |
| 404 for every refusal | Hides the most | An Observer gets "not found" on a board they are looking at | Confuses users and the client. |
| Skip the step when the trusted-client header is present | Works for today's internal callers | Anyone can send the header | It is spoofable. Recognizing the served endpoint is not. |

## Consequences

- **Positive:**
  - Every workspace, board and board-item request is checked in one place, and new request types are closed until they declare their access.
  - Cross-board writes through a chosen `BoardId` become impossible.
  - Board roles and visibility mean what the client shows.
  - Unknown IDs answer 404 instead of a 500.
  - R-10 and R-30 reuse the same access-level order.
- **Negative:**
  - Every request type gains a declaration, and the matrix gains a required-access value per line.
  - Each request costs up to three extra queries to resolve the owning board and the access level (spec #27, NFR-203).
  - Body `BoardId` fields stay in the contract but are ignored, so they are misleading until R-24 removes or rejects them.
  - Workspace members change Workspace and Public boards in their workspace without a board role. So removing such a person from one board does not stop their Member access while they stay in the workspace.
  - Internal calls stay unchecked until R-09, including `AddUserCard`, which can add any user to any board.
  - The client still shows edit controls to read-only users. Refusals appear as messages.
- **Follow-up work:**
  - R-09 removes the internal-call exception together with the gRPC anonymous markers.
  - R-10 applies the access-level order to the SignalR hub and the Automations and SourceControl endpoints.
  - R-24 keeps 404, 403 and 409, and decides whether body IDs that disagree with the route are rejected.
  - Any future endpoint that changes a board's visibility clears the remembered access answers.
  - Roadmap items from spec #27's flagged concerns: a role-aware client, limiting the user directory, and the workspace Public switch.
