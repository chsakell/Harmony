# Authorization matrix

Which `Harmony.Api` endpoints need a login, which ones a user who is not a member of a workspace or board can still use, and which permission each administration endpoint needs. The Api tests check every line against the running Api (`dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true`, see `AGENTS.md`). The rules and the format are in `docs/features/22-api-authorization-matrix/` and `docs/features/25-authenticated-by-default-api/` (spec and plan).

- **Scope** says what the endpoint acts on:
  - `public`: open without a login, on purpose;
  - `self`: the caller's own data;
  - `resource`: a workspace, or a board and anything in it;
  - `administration`: roles and user administration;
  - `user`: another user's account or settings. No endpoint has this scope since #25: a read of another user's data by ID is `administration` or `resource`, or takes the user from the login (`self`).
- **Anonymous** is the result with no login. `refused` means 401 is expected: every endpoint needs a login unless it is one of the six public endpoints, which have `-`. A known gap would be marked `gap R-07`; R-07 closed the last one, and an `administration` endpoint may never have one.
- **Non-member** is the result for a logged-in user who is not a member. It applies to `resource` endpoints only. `refused` means 403 or 404 is expected (the tests also require 404, because the fixtures are Private boards). A known gap would be marked `gap R-08`; R-08 closed the last one.
- **Non-admin** is the result for a logged-in user who does not hold the endpoint's required permission. It applies to `administration` endpoints only, where it is always `refused`: 403 is expected, and there is no known gap. Other endpoints have `-`. The rules are in `docs/features/25-authenticated-by-default-api/`.
- **Bindings** tell the tests which resource an ID names, when the name alone does not say (`name=kind`, and optionally a fixed `body=<json>` last). An `administration` endpoint names its required permission with `permission=<value>`, for example `permission=Permissions.Roles.View`. A `resource` endpoint states its required access with `access=<value>`: `read` (anyone who can see the board), `change` (board Admins and Members), `board-admin` (board Admins), `workspace-member` (members of the workspace) or `workspace-creator` (the workspace creator). Every `resource` line states one and no other line does (`docs/features/27-board-card-workspace-authorization/`, FR-260). Neither `permission=` nor `access=` is sent with the request.
- **Role rules** have no column: their rows come from `access=`, and they allow no known gap. Each runs on a new fixture with its user's membership: the Observer on a Private board (`read` let in; `change` and `board-admin` 403), a public reader on a Public board (the same), a workspace member on a Workspace board (`read` and `change` let in; `board-admin` 403), a board Member on a Private board (`change` let in; `board-admin` 403), and a workspace member on a Private board (`workspace-member` let in; `workspace-creator` 403). A refused row also proves that nothing was stored, written or published (`docs/features/27-board-card-workspace-authorization/`, *Matrix rules*).

A new endpoint fails the tests until it has a line here. Keep the lines sorted by Route, then Method (ordinal).

## Baselines

<!--
  WARNING: each baseline must equal the number of known-gap marks below, and the tests fail when they differ.
  Lowering a baseline closes a gap. RAISING ONE ADDS A KNOWN GAP: an endpoint that ships open. Review such a
  change as a security decision (spec, Flagged concern 9).
-->

- Anonymous known gaps: 0
- Non-member known gaps: 0

## Endpoints

| Route | Method | Scope | Anonymous | Non-member | Non-admin | Bindings |
|---|---|---|---|---|---|---|
| api/Board | POST | resource | refused | refused | - | access=workspace-member; body={"Title":"Matrix","Description":"Matrix","WorkspaceId":"","Visibility":0,"BoardType":0,"Key":"MTRX"} |
| api/Board/userboards | GET | self | refused | - | - |  |
| api/Board/{boardId:guid}/work-items | GET | resource | refused | refused | - | access=read |
| api/Board/{id:guid}/archived-items | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/backlog | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/boardlists | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/info | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/issuetypes | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/lists/{listId:guid} | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/load | POST | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/members | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/members | POST | resource | refused | refused | - | access=board-admin; id=board |
| api/Board/{id:guid}/members/search | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/members/{userId} | DELETE | resource | refused | refused | - | access=board-admin; id=board |
| api/Board/{id:guid}/members/{userId}/status | PUT | resource | refused | refused | - | access=board-admin; id=board |
| api/Board/{id:guid}/movecardstobacklog | PUT | resource | refused | refused | - | access=change; id=board |
| api/Board/{id:guid}/movecardstosprint | PUT | resource | refused | refused | - | access=change; id=board |
| api/Board/{id:guid}/positions | PUT | resource | refused | refused | - | access=change; id=board |
| api/Board/{id:guid}/reactivatecards | PUT | resource | refused | refused | - | access=change; id=board |
| api/Board/{id:guid}/sprints | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/sprints | POST | resource | refused | refused | - | access=change; id=board; body={"BoardId":"","SprintId":null,"Name":"Matrix","Goal":"Matrix","StartDate":"2026-01-01T00:00:00","EndDate":"2026-01-15T00:00:00"} |
| api/Board/{id:guid}/sprints/details | GET | resource | refused | refused | - | access=read; id=board |
| api/Board/{id:guid}/sprints/{sprintId:guid}/cards/pending | GET | resource | refused | refused | - | access=read; id=board |
| api/BoardLists/{id:guid}/title | PUT | resource | refused | refused | - | access=change; id=list |
| api/Cards | POST | resource | refused | refused | - | access=change; IssueType.Id=issuetype |
| api/Cards/backlog | POST | resource | refused | refused | - | access=change; IssueType.Id=issuetype |
| api/Cards/backlog/{id:guid} | PUT | resource | refused | refused | - | access=change; id=card; IssueType.Id=issuetype |
| api/Cards/search | GET | resource | refused | refused | - | access=read; skipCardId=card2 |
| api/Cards/{id:guid} | GET | resource | refused | refused | - | access=read; id=card |
| api/Cards/{id:guid}/activity | GET | resource | refused | refused | - | access=read; id=card |
| api/Cards/{id:guid}/attachments/{attachmentId:guid} | DELETE | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/childissue | POST | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/dates | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/description | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/issuetype | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/labels | GET | resource | refused | refused | - | access=read; id=card |
| api/Cards/{id:guid}/labels | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/links | POST | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/members | GET | resource | refused | refused | - | access=read; id=card |
| api/Cards/{id:guid}/members | POST | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/members/{userId} | DELETE | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/move | PUT | resource | refused | refused | - | access=change; id=card; UpdateId=new |
| api/Cards/{id:guid}/status | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/storypoints | PUT | resource | refused | refused | - | access=change; id=card |
| api/Cards/{id:guid}/title | PUT | resource | refused | refused | - | access=change; id=card |
| api/CheckListItems/{id:guid}/checked | PUT | resource | refused | refused | - | access=change; id=checklistitem |
| api/CheckListItems/{id:guid}/description | PUT | resource | refused | refused | - | access=change; id=checklistitem |
| api/CheckListItems/{id:guid}/duedate | PUT | resource | refused | refused | - | access=change; id=checklistitem |
| api/CheckLists | POST | resource | refused | refused | - | access=change |
| api/CheckLists/{id:guid} | DELETE | resource | refused | refused | - | access=change; id=checklist |
| api/CheckLists/{id:guid}/items | POST | resource | refused | refused | - | access=change; id=checklist |
| api/CheckLists/{id:guid}/title | PUT | resource | refused | refused | - | access=change; id=checklist; ListId=checklist |
| api/Comments | POST | resource | refused | refused | - | access=change |
| api/Comments/{cardId:guid} | GET | resource | refused | refused | - | access=read |
| api/Comments/{commentId:guid} | POST | resource | refused | refused | - | access=change |
| api/Comments/{commentId:guid} | PUT | resource | refused | refused | - | access=change |
| api/Files | POST | resource | refused | refused | - | access=change |
| api/Files/profile-picture | POST | self | refused | - | - |  |
| api/Labels | POST | resource | refused | refused | - | access=change |
| api/Labels/{id:guid} | DELETE | resource | refused | refused | - | access=change; id=label |
| api/Labels/{id:guid}/title | PUT | resource | refused | refused | - | access=change; id=label |
| api/Links/{id:guid} | DELETE | resource | refused | refused | - | access=change; id=link |
| api/Lists | POST | resource | refused | refused | - | access=change |
| api/Lists/{id:guid}/status | PUT | resource | refused | refused | - | access=change; id=list |
| api/Retrospectives | POST | resource | refused | refused | - | access=change |
| api/Search | GET | self | refused | - | - |  |
| api/Search/advanced | GET | self | refused | - | - |  |
| api/Search/advanced | POST | resource | refused | refused | - | access=read |
| api/Sprints/{id:guid} | DELETE | resource | refused | refused | - | access=change; id=sprint |
| api/Sprints/{id:guid} | GET | resource | refused | refused | - | access=read; id=sprint |
| api/Sprints/{id:guid}/cards | GET | resource | refused | refused | - | access=read; id=sprint |
| api/Sprints/{id:guid}/cards | POST | resource | refused | refused | - | access=change; id=sprint; IssueType.Id=issuetype |
| api/Sprints/{id:guid}/complete | POST | resource | refused | refused | - | access=change; id=sprint |
| api/Sprints/{id:guid}/reports | GET | resource | refused | refused | - | access=read; id=sprint |
| api/Sprints/{id:guid}/start | PUT | resource | refused | refused | - | access=change; id=sprint |
| api/UserNotifications | GET | self | refused | - | - |  |
| api/UserNotifications | POST | self | refused | - | - |  |
| api/Workspace | GET | self | refused | - | - |  |
| api/Workspace | POST | resource | refused | refused | - | access=workspace-creator |
| api/Workspace/{id:guid} | GET | resource | refused | refused | - | access=workspace-member; id=workspace |
| api/Workspace/{id:guid}/boards | GET | resource | refused | refused | - | access=workspace-member; id=workspace |
| api/Workspace/{id:guid}/info | GET | resource | refused | refused | - | access=workspace-member; id=workspace |
| api/Workspace/{id:guid}/members | GET | resource | refused | refused | - | access=workspace-member; id=workspace |
| api/Workspace/{id:guid}/members/add | POST | resource | refused | refused | - | access=workspace-creator; id=workspace |
| api/Workspace/{id:guid}/members/remove | POST | resource | refused | refused | - | access=workspace-creator; id=workspace |
| api/Workspace/{id:guid}/members/search | GET | resource | refused | refused | - | access=workspace-member; id=workspace |
| api/Workspace/{id:guid}/rename | PUT | resource | refused | refused | - | access=workspace-creator; id=workspace |
| api/Workspace/{id:guid}/status | PUT | resource | refused | refused | - | access=workspace-creator; id=workspace |
| api/identity/account | GET | self | refused | - | - |  |
| api/identity/account/ChangePassword | PUT | self | refused | - | - |  |
| api/identity/account/UpdateProfile | PUT | self | refused | - | - |  |
| api/identity/account/profile-picture/{userId} | POST | self | refused | - | - |  |
| api/identity/role | GET | administration | refused | - | refused | permission=Permissions.Roles.View |
| api/identity/role | POST | administration | refused | - | refused | permission=Permissions.Roles.Create |
| api/identity/role/permissions/update | PUT | administration | refused | - | refused | permission=Permissions.RoleClaims.Edit |
| api/identity/role/permissions/{roleId} | GET | administration | refused | - | refused | permission=Permissions.RoleClaims.View |
| api/identity/role/{id} | DELETE | administration | refused | - | refused | permission=Permissions.Roles.Delete |
| api/identity/token | POST | public | - | - | - |  |
| api/identity/token/refresh | POST | public | - | - | - |  |
| api/identity/user | GET | administration | refused | - | refused | permission=Permissions.Users.View |
| api/identity/user | POST | public | - | - | - |  |
| api/identity/user/confirm-email | GET | public | - | - | - |  |
| api/identity/user/forgot-password | POST | public | - | - | - |  |
| api/identity/user/reset-password | POST | public | - | - | - |  |
| api/identity/user/roles/{id} | GET | administration | refused | - | refused | permission=Permissions.Users.View |
| api/identity/user/roles/{id} | PUT | administration | refused | - | refused | permission=Permissions.Users.Edit |
