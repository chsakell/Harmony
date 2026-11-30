---
id: 27
title: Board, card and workspace authorization
artifact: plan
status: approved            # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-11-30
created: 2026-11-30
spec: ./spec.md
---

# Plan: Board, card and workspace authorization

## Approach

Access is checked by one MediatR pipeline behaviour, `ResourceAuthorizationBehavior<TRequest,TResponse>`, registered in `AddApplicationLayer` (ADR rules 1-7). Only Harmony.Api calls `AddApplicationLayer`.

Each request type that a `resource` endpoint sends implements `IResourceRequest` with explicit interface members, so the members are neither model-bound nor serialized by the client, which shares the command classes. Through them it declares:
- its required access;
- its IDs: one primary resource, same-board resources, visible-only resources;
- where the resolved owning board is written.

How a request is checked:
- `ResourceAuthorizer` resolves every declared ID through a new `IResourceAccessService` (Infrastructure, EF Core, `IgnoreQueryFilters`) and works out the caller's access level with one pure function, `AccessLevels.Decide`.
- It then allows the request, or refuses it as hidden or forbidden. The behaviour throws `AccessRefusedException` before the handler runs.
- A global MVC filter in the Api turns that exception into the 404 or 403 envelope. It also turns handler results carrying `ResultCode.NotFound`, `UnauthorisedAccess` or `Conflict` into 404, 403 or 409.
- Each hidden or forbidden refusal is logged once.

What the step skips:
- gRPC calls, which `ICurrentUserService.IsInternalCall` recognizes from the endpoint's `GrpcMethodMetadata`, never from the header.
- Requests sent from inside a handler: a scoped `ResourceAuthorizationContext` remembers that the outer request was authorized.

Rules that need stored data stay in the handlers: the last Admin, the workspace-member condition, the comment author, the creator, the cascade, and filtered search and board lists.

Nothing is cached between requests, and the 5-minute access cache is removed (Flagged concern 15). Only the board member list cache is cleared on change.

Proof:
- The R-04 matrix gains an `access=` binding (FR-260) and five rules built on new harness users and fixture options.
- Unit tests cover the decision table.
- Integration tests cover resolution and the cascade on SQL Server and PostgreSQL.
- Api tests cover the other FRs.

Tests come first (testing-strategy and traceability ADRs).

### Decisions on the spec's open points

| Point | Decision |
|---|---|
| **Q13: matrix format** | **Required access:** each `resource` line gains an `access=<value>` binding, like #25's `permission=`. <br>- Values: `read`, `change`, `board-admin`, `workspace-member` or `workspace-creator`. <br>- The parser stores it in `MatrixLine.Access` (enum `RequiredAccess` in the test project), not in `Bindings`, so it is never sent. <br>- It is required on `resource` lines and forbidden elsewhere. A missing, unknown or misplaced value fails the parse with `line N ...` (FR-260). <br>- The header stays at 7 cells. <br>**New rules:** they get no columns. Their rows and expectations come from `access=`, and they have no known-gap marks or baselines (spec, *Matrix rules*). |
| **The exact required access per line** | **Counts:** 80 lines: 23 `read`, 43 `change`, 3 `board-admin`, 6 `workspace-member`, 5 `workspace-creator`. <br>**`read` (23):** <br>- `api/Board/{id}`: `GET` on `archived-items`, `backlog`, `boardlists`, `info`, `issuetypes`, `lists/{listId}`, `members`, `members/search`, `sprints`, `sprints/details`, `sprints/{sprintId}/cards/pending`; `POST load`. <br>- `GET api/Board/{boardId}/work-items`. <br>- `GET` on `api/Cards/search`, `api/Cards/{id}`, `/activity`, `/labels`, `/members`. <br>- `GET api/Comments/{cardId}`. <br>- `POST api/Search/advanced`. <br>- `GET` on `api/Sprints/{id}`, `/cards`, `/reports`. <br>**`board-admin` (3):** `POST`, `DELETE` and `PUT .../status` on `api/Board/{id}/members`. <br>**`workspace-member` (6):** `POST api/Board`; `GET api/Workspace/{id}`, `/boards`, `/info`, `/members`, `/members/search`. <br>**`workspace-creator` (5):** `POST api/Workspace`; `/members/add`, `/members/remove`, `/rename`, `/status`. <br>**`change` (43):** all other `resource` lines. |
| **How a request declares** (NFR-202) | `IResourceRequest { RequiredAccess RequiredAccess { get; } void Declare(IResourceDeclaration d); }`. <br>`IResourceDeclaration` has: <br>- `Primary(kind, Guid id)`; <br>- `OptionalPrimary(kind, Guid? id)`, used only by `CreateOrEditWorkspaceCommand` and `AdvancedSearchCommand`; when it is absent, nothing is checked; <br>- `SameBoard(kind, Guid? id)`; <br>- `SameBoard(kind, IEnumerable<Guid>? ids)`; <br>- `VisibleOnly(kind, Guid? id)`, used only for `CreateLinkCommand.TargetCardId`; <br>- `WritesOwningBoardTo(Action<Guid>)`. <br>`BaseBoardCommand` gets a protected helper that writes `BoardId`. A string ID (`CreateBoardCommand.WorkspaceId`) that does not parse counts as unknown, so the caller gets hidden instead of a `Guid.Parse` exception. |
| **The guard test for declarations** (NFR-202) | `Harmony.Application.UnitTests/Authorization/RequestDeclarationTests` has three tests. <br>1. **`EveryRequestType_DeclaresAccessOrIsListed`:** every concrete `IBaseRequest` type in `Harmony.Application` either implements `IResourceRequest` or is on `UndeclaredRequests`, a list next to the test. Each listed type has a category (`self`, `public`, `administration` or `internal`) and a reason. <br>2. **`ListedInternalOrSelf_NotSentAsResourceByControllers`:** it reads `src/Services/Harmony.Api/Controllers/**/*.cs` from the repository root and fails if an `internal`-listed type appears there. <br>3. **`EveryIdProperty_IsDeclaredOrExempt`:** <br>- It creates each declared type with `RuntimeHelpers.GetUninitializedObject`. <br>- It fills every ID-like member with a distinct value: `Guid`, `Guid?` and string members ending in `Id`; `List<Guid>` members ending in `Ids` and `Cards`; one level of nested `Id` (`IssueType.Id`); `Dictionary<Guid,...>` keys (`ListPositions`). <br>- It calls `Declare` with a recording declaration. <br>- It fails unless each value is declared, written back (`BoardId`), or on `ExemptIds` with a reason (*Per-request declarations*). Today's matrix cannot catch a missing same-board declaration, because every fixture ID is on one board. <br>These tests run in the plain test command, which the Build job runs. They check every request type, so they need no mapping from actions to request types. <br>**The `internal` category goes beyond the spec's list of `self`, `public` and `administration`.** It is for types that no controller sends: the spec's requirement does not cover them, and listing them keeps the scan complete. It is recorded as a decision here. <br>**Declarations and lines agree:** the matrix rules check it. A wrong `read`, `change` or `board-admin` makes an Observer, Board Member or workspace-member row fail. |
| **Body IDs and route IDs** (FR-206) | The step writes the resolved owning board into the request's `BoardId`, so handlers, SignalR messages and the card summary act on the right board. <br>Board routes: these actions copy the route `{id}` into the command: `POST /members`, `PUT /members/{userId}/status` (the action gains a `string userId` parameter and copies it too), `/positions` (its parameter `boardId` binds from the query string and is `Guid.Empty` today; it is renamed `id`), `POST /sprints`, `/movecardstosprint`, `/reactivatecards`, `/movecardstobacklog`. <br>Sprint routes: `POST {id}/cards`, `PUT {id}/start` and `POST {id}/complete` copy `{id}` into `SprintId`. <br>Other routes keep their body IDs. The step checks exactly the IDs the handler uses, and other route-versus-body mismatches belong to R-24. |
| **Owning board for retrospectives** (FR-209) | The access level comes from `Retrospective.ParentBoardId`. The board written into the request and the same-board comparison stay the retrospective board itself. |
| **Refusal transport** | The step throws `AccessRefusedException(code, message, ...)`, because the response types are mixed: `Result<T>`, `IResult<T>`, `PaginatedResult<T>` (internal constructors) and `IResult`. Handler refusals return `Result.Fail` with a code, as today. `AccessRefusalFilter` (`IAsyncExceptionFilter` and `IAsyncAlwaysRunResultFilter`) maps both. `InactiveWorkspace` and `Ok` failures stay 200. <br>The **exception** mapping lands in T4. The **result-code** mapping lands in T6, in the same commit that removes `GetBoardHandler`'s `UnauthorisedAccess` refusal. Otherwise that refusal would turn the `load` known-gap row into a 403 before its line is flipped. |
| **Nested requests and missing primaries** | The scoped flag "outer request authorized" is set only after an **Allowed** decision on a declared outer request, and only for that request's duration. <br>- An undeclared outer request (`self`) does not set it, so any resource request it sends is still checked. <br>- When an `OptionalPrimary` is absent, nothing else in that request is checked, and that request type declares no `SameBoard` IDs. `AdvancedSearchCommand.ListId` is a filter (see the per-request table). |
| **Refusals from handlers** (NFR-206) | `AccessRefusalFilter` logs them too. A handler refusal is a 403 or 404 result: FR-224, FR-226, FR-227, and the FR-213 defence. The entry uses the scoped `ResourceAuthorizationContext`: the request type, the owning board or workspace kind and ID, and the required access the step recorded. It holds the same fields as a step refusal, and its status is the mapped one. |
| **Messages** (NFR-205) | **From the step:** "The requested item was not found." (`NotFound`) and "You are not authorized to access this resource." (`UnauthorisedAccess`), through `IStringLocalizer<AccessMessages>`, a non-generic marker class, because the behaviour is generic. <br>**From the handlers:** <br>- "Only the workspace creator can add new people to this workspace." <br>- "Only a board Admin can add new people to this board." <br>- "A board must keep at least one Admin." <br>- "The workspace creator cannot be removed from the workspace." <br>- "Removing this member would leave {0} board without an Admin." / "... {0} boards ..." (FR-234). <br>- FR-227 uses the forbidden message. <br>`ResultCode` gains `NotFound = 3` and `Conflict = 4`, appended so existing values keep their numbers. |
| **Caching** (concern 15, NFR-203, FR-240 to FR-243) | Access answers are not remembered between requests. `CacheKeys.BoardMemberAccess` and both handler helpers are deleted. <br>`CacheKeys.BoardMembers(boardId)` is cleared through `ICacheService.RemoveAsync`, so the configured provider (Redis in multi-instance setups) is used. This happens on board member add, remove and role change, on a board auto-add in `AddUserCard`, and for every board touched by the workspace cascade. |
| **Internal calls** (FR-215, FR-216) | `ICurrentUserService.IsInternalCall` is true when `HttpContext.GetEndpoint()` has `GrpcMethodMetadata`. With no endpoint it is false, so a request with no user is hidden. `AddUserCardCommandHandler` switches from `IsTrustedClientRequest` to `IsInternalCall` for the FR-226 branch. `CreateLink` and `DeleteLink` keep their header check, because the step has already run for REST callers. |
| **Search visibility** (FR-210, FR-211) | **"Boards the user can see":** `IBoardService.GetUserBoards`, which already gives workspace boards for workspace members and member boards for board members, both subsets of the visible set. `GET api/Cards/search` adds the declared board. Public boards in other workspaces are not searched; FR-210 only requires that nothing invisible is returned. <br>**Database search:** `DatabaseSearchService` applies `boards`, matching the list's board, or the issue type's board for backlog cards. <br>**Card search:** `ICardService.SearchWorkspaceCards` and `CountWorkspaceCards` gain a trailing `IReadOnlyCollection<Guid>? boardIds = null`. `SearchCardsHandler` always passes it, and the existing tests compile unchanged. <br>**Not declared:** `skipCardId`, which only excludes. |
| **FR-214 comparison** | `FixtureSnapshot` reads, with `AsNoTracking` and `IgnoreQueryFilters`: <br>- the fixture's workspace, and workspaces whose creator is the caller; <br>- the workspace's `UserWorkspaces` and its `Boards`, which shows a created board or retrospective; <br>- for those boards: `UserBoards`, `BoardLists`, `IssueTypes`, `Sprints`, `Labels`, `Retrospectives` (by parent); <br>- cards by list or issue type, children included, with their `UserCards`, `CardLabels`, `CheckLists`, `CheckListItems`, `Comments`, `Attachments`, `Links` and `CardActivities`. <br>Each set is serialized to JSON in ID order, `DateUpdated` included, and before and after must be equal. <br>Publisher: no `PublishedMessage` whose payload JSON contains any of the fixture's IDs. <br>`POST api/Files`: the file count under the host's `Files` folder is unchanged. |
| **Flagged concerns** | Recorded in `spec.md` as "Accepted as proposed (chsakell, 2026-11-30, with `sdlc:spec-approved`)" on each open row, confirmed by chsakell on 2026-11-30. <br>- 1, 5 and 14: as specified. <br>- 2, 7, 8 and 15: overview (T13). <br>- 4: roadmap R-24 note (T13). <br>- 6: upgrade note and query in the PR (T14). <br>- 9: 8 minutes, and a dated note in spec #22 NFR-001 (T13). <br>- 10: separate harmony-docs PR (T13). <br>- 11: rollback notes. <br>- 12: roadmap item (T13). <br>- 13: test-first task order; FR-250, FR-251 and FR-260's local check are verification only (T14). |

### Per-request declarations

There are 80 request types, one per `resource` line. Abbreviations: **P** primary, **S** same board, **V** visible only, **W** the owning board is written to `BoardId`. **Not declared** lists ID members left out on purpose; each one is in `ExemptIds` with the reason given here. User IDs (`UserId`, `Members`, `Assignees`) are not resources, and `UpdateId` is a SignalR correlation ID.

| Task | Request type | Access | Declares | Not declared (reason) |
|---|---|---|---|---|
| T5 | `CreateOrEditWorkspaceCommand` | workspace-creator | P? Workspace `WorkspaceId` (optional: absent means create, FR-213) | |
| T5 | `LoadWorkspaceQuery`, `GetWorkspaceQuery`, `GetWorkspaceBoardsQuery`, `GetWorkspaceUsersQuery`, `SearchWorkspaceUsersQuery` | workspace-member | P Workspace `WorkspaceId` | |
| T5 | `AddWorkspaceMemberCommand`, `RemoveWorkspaceMemberCommand` | workspace-creator | P Workspace `WorkspaceId` | |
| T5 | `UpdateWorkspaceStatusCommand`, `RenameWorkspaceStatusCommand` | workspace-creator | P Workspace `Id` | |
| T5 | `CreateBoardCommand` | workspace-member | P Workspace `WorkspaceId` (string) | |
| T6 | `GetBoardQuery` | read | P Board | `SprintId`, `IssueTypeIds`, `ListIds`: filters already limited to the board by `CardItemFilterSpecification`. The client keeps the previous board's filters when the component is reused for another board (`Board.razor.cs:51-62`), so declaring them would lock users out. |
| T6 | `GetBoardInfoQuery`, `GetBoardUsersQuery`, `SearchBoardUsersQuery`, `GetBacklogQuery`, `GetArchivedItemsQuery`, `GetIssueTypesQuery`, `GetSprintsQuery`, `GetSprintsSummaryQuery`, `GetBoardListsQuery` | read | P Board | |
| T6 | `LoadBoardListQuery` | read | P Board | `BoardListId`, `SprintId`: filters limited to the board |
| T6 | `GetWorkItemsQuery` | read | P Board | `IssueTypes`, `BoardLists`, `Sprints`: filters limited to the board |
| T6 | `GetPendingSprintCardsQuery` | read | P Board; S Sprint `SprintId` | |
| T6 | `AddUserBoardCommand`, `RemoveUserBoardCommand`, `UpdateUserBoardAccessCommand` | board-admin | P Board | |
| T6 | `UpdateListsPositionsCommand` | change | P Board; S List (`ListPositions` keys) | |
| T6 | `CreateEditSprintCommand` | change | P Board; S Sprint `SprintId?` | |
| T6 | `MoveToSprintCommand` | change | P Board; S Sprint `SprintId`, List `BoardListId`, Card `Cards` | |
| T6 | `ReactivateCardsCommand` | change | P Board; S List `BoardListId`, Card `Cards` | |
| T6 | `MoveToBacklogCommand` | change | P Board; S Card `Cards` | |
| T6 | `UpdateListTitleCommand`, `UpdateListStatusCommand` | change | P List `ListId`; W | |
| T6 | `CreateListCommand` | change | P Board | |
| T6 | `CreateRetrospectiveCommand` | change | P Board; S Sprint `SprintId?` | |
| T6 | `GetSprintQuery`, `GetSprintReportsQuery`, `GetSprintCardsQuery` | read | P Sprint `SprintId` | |
| T6 | `CreateSprintIssueCommand` | change | P Sprint `SprintId`; S List `BoardListId`, IssueType `IssueType.Id`; W | |
| T6 | `StartSprintCommand` | change | P Sprint; W | |
| T6 | `CompleteSprintCommand` | change | P Sprint; S Sprint `MoveToSprintId?`; W | |
| T7 | `LoadCardQuery`, `GetCardLabelsQuery`, `GetCardActivityQuery`, `GetCardMembersQuery`, `GetCardCommentsCommandQuery` | read | P Card `CardId` | |
| T7 | `CreateCardCommand` | change | P Board; S List `ListId`, Sprint `SprintId?`, IssueType `IssueType.Id` | |
| T7 | `CreateBacklogCommand` | change | P Board; S IssueType `IssueType.Id` (a backlog card's board is its issue type's) | |
| T7 | `UpdateBacklogCommand` | change | P Card; S IssueType `IssueType.Id`; W | |
| T7 | `CreateChildIssueCommand` | change | P Card; S List `ListId`; W | |
| T7 | `MoveCardCommand` | change | P Card; S List `ListId?`; W | |
| T7 | `UpdateCardDescriptionCommand`, `UpdateCardStoryPointsCommand`, `UpdateCardTitleCommand`, `UpdateCardStatusCommand`, `UpdateCardDatesCommand`, `AddUserCardCommand`, `RemoveUserCardCommand`, `CreateCheckListCommand`, `CreateCommentCommand`, `UploadCardFileCommand` | change | P Card `CardId`; W | |
| T7 | `UpdateCardIssueTypeCommand` | change | P Card; S IssueType `IssueTypeId`; W | |
| T7 | `ToggleCardLabelCommand` | change | P Card; S Label `LabelId`; W | |
| T7 | `RemoveCardAttachmentCommand` | change | P Card; S Attachment `AttachmentId`; W | |
| T7 | `CreateLinkCommand` | change | P Card `SourceCardId`; V Card `TargetCardId?`; W | |
| T7 | `DeleteLinkCommand` | change | P Link `LinkId`; W | |
| T7 | `UpdateListItemDescriptionCommand`, `UpdateListItemDueDateCommand` | change | P CheckListItem `ListItemId`; W | |
| T7 | `UpdateListItemCheckedCommand` | change | P CheckListItem `ListItemId`; S Card `CardId`; W | |
| T7 | `CreateCheckListItemCommand` | change | P CheckList `CheckListId`; S Card `CardId`; W | |
| T7 | `UpdateCheckListTitleCommand` | change | P CheckList `ListId` (a checklist, matrix binding `ListId=checklist`); W | |
| T7 | `DeleteCheckListCommand` | change | P CheckList `CheckListId`; W | |
| T7 | `UpdateCommentCommand` | change | P Comment `CommentId` | |
| T7 | `DeleteCommentCommand` | change | P Comment `CommentId`; S Card `CardId`; W | |
| T7 | `CreateCardLabelCommand` | change | P Board; S Card `CardId?` (it sends `ToggleCardLabelCommand` with it) | |
| T7 | `UpdateLabelTitleCommand`, `RemoveCardLabelCommand` | change | P Label `LabelId` | |
| T8 | `SearchCardsQuery` | read | P Board `BoardId` | `SkipCardId`: only excludes |
| T8 | `AdvancedSearchCommand` | read | P? Board `BoardId?` | `ListId`: a filter; FR-210 limits results to visible boards. The client keeps a stale list when the board changes (`AdvancedSearchModal.razor.cs:74-79`). |

**Nested sends:** each of these is checked as part of its outer request and uses only declared or stored IDs:
- `AddUserBoard` → `AddWorkspaceMember` (removed in T9);
- `LoadCard` → `GetIssueTypes`, `GetBoardLists` (stored board);
- `CreateChildIssue` → `GetIssueTypes`;
- `CreateCardLabel` → `ToggleCardLabel` (declared `CardId`);
- `CompleteSprint` → `MoveToBacklog`, `CreateEditSprint`, `MoveToSprint` (declared `MoveToSprintId`);
- `CardService.MoveCardsToSprint` and `ReactivateCards` → `GetIssueTypes`.

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Shared/Harmony.Shared/Wrapper/ResultCode.cs` | modify | `NotFound`, `Conflict` (NFR-205) |
| `src/Core/Harmony.Application/Authorization/RequiredAccess.cs`, `ResourceKind.cs`, `AccessLevel.cs` | new | Enums: Read/Change/BoardAdmin/WorkspaceMember/WorkspaceCreator; Workspace/Board/List/Card/CheckList/CheckListItem/Comment/Attachment/Link/Label/IssueType/Sprint; None/PublicReader/Observer/Member/Admin |
| `.../Authorization/AccessLevels.cs` | new | `Decide(BoardAccessFacts)`: the access-level order (Definitions) |
| `.../Authorization/BoardAccessFacts.cs`, `WorkspaceAccessFacts.cs` | new | `(BoardId, WorkspaceId, Visibility, Role?, IsWorkspaceMember, ParentBoardId?)`; `(WorkspaceId, IsCreator, IsMember)` |
| `.../Authorization/IResourceRequest.cs`, `IResourceDeclaration.cs` | new | Declarations (NFR-202) |
| `.../Authorization/ResourceAuthorizer.cs` (+ `IResourceAuthorizer`), `AccessDecision.cs` | new | Resolves declarations; returns Allowed(owning board, caller level) or Refused(Hidden/Forbidden, kind, id) (FR-201 to FR-209, FR-220 to FR-223, FR-230) |
| `.../Authorization/ResourceAuthorizationBehavior.cs`, `ResourceAuthorizationContext.cs`, `AccessMessages.cs` | new | Pipeline step; scoped context (outer request flag, decision); localizer marker |
| `.../Exceptions/AccessRefusedException.cs` | new | Code, message, user, request type, kind, id, required access |
| `.../Contracts/Services/Authorization/IResourceAccessService.cs` | new | `GetOwningBoardAsync(kind, id)`, `GetOwningBoardsAsync(kind, ids)` (id → board), `GetBoardAccessAsync(boardId, userId)`, `GetWorkspaceAccessAsync(workspaceId, userId)` |
| `.../Contracts/Services/ICurrentUserService.cs` | modify | `bool IsInternalCall` |
| `.../Extensions/ServiceCollectionExtensions.cs` | modify | `cfg.AddOpenBehavior(typeof(ResourceAuthorizationBehavior<,>))`, scoped context, authorizer |
| `.../Models/BaseBoardCommand.cs` | modify | Protected helper writing `BoardId` from the owning board |
| The 80 request types under `.../Features/**` (*Per-request declarations*) | modify | Implement `IResourceRequest` |
| `.../Constants/CacheKeys.cs` | modify | Remove `BoardMemberAccess` |
| `.../Features/Boards/Queries/Get/GetBoardHandler.cs`, `.../Lists/Queries/LoadBoardList/LoadBoardListHandler.cs` | modify | Remove the access checks and helpers (moved to the step); `InactiveWorkspace` stays |
| `.../Features/Boards/Commands/AddUserBoard/AddUserBoardCommandHandler.cs` | modify | FR-224: no workspace add; refuse outsiders; workspace taken from the board, not `UserBoards`; cache clear |
| `.../Boards/Commands/RemoveUserBoard/...Handler.cs`, `.../UpdateUserBoardAccess/...Handler.cs` | modify | FR-225 last Admin; cache clear |
| `.../Cards/Commands/AddUserCard/AddUserCardCommandHandler.cs` | modify | FR-226 for REST, with the added user's level from `AccessLevels.Decide`; today's path for `IsInternalCall`; the email URL no longer reads `userBoard.Board`, which is null for workspace-level access (`:122`); cache clear on board add |
| `.../Comments/Commands/UpdateComment/...Handler.cs`, `.../DeleteComment/...Handler.cs` | modify | FR-227: author check returns `UnauthorisedAccess` with the forbidden message |
| `.../Workspaces/Commands/RemoveMember/RemoveWorkspaceMemberCommandHandler.cs` | modify | FR-232, FR-233, FR-234 |
| `.../Workspaces/Commands/Create/CreateOrEditWorkspaceCommandHandler.cs` | modify | FR-213: an ID that names no workspace gets `NotFound` (defence behind the step) |
| `.../Workspaces/Queries/GetWorkspaceBoards/GetWorkspaceBoardsHandler.cs` | modify | FR-211: only visible boards |
| `.../Cards/Queries/SearchCards/SearchCardsHandler.cs`, `.../Search/Commands/AdvancedSearch/AdvancedSearchCommandHandler.cs` | modify | FR-210 |
| `.../Contracts/Repositories/IUserBoardRepository.cs`, `IUserWorkspaceRepository.cs`, `Contracts/Services/Management/ICardService.cs` | modify | `CountAdminsAsync(boardId)`, `CountBoardsWithOnlyAdminAsync(workspaceId, userId)`, `RemoveMemberWithBoardMembershipsAsync(workspaceId, userId)` → affected board IDs; `boardIds` parameter |
| `src/Infrastructure/Harmony.Infrastructure/Services/Authorization/ResourceAccessService.cs` | new | One query per resolution and per facts read; `IgnoreQueryFilters` (child cards, inactive workspaces) |
| `.../Repositories/UserBoardRepository.cs`, `UserWorkspaceRepository.cs` | modify | The methods above; the cascade in one `SaveChangesAsync` |
| `.../Services/Management/BoardService.cs` | modify | FR-252: unknown board → `false` |
| `.../Services/Management/CardService.cs`, `.../Services/Search/DatabaseSearchService.cs` | modify | Apply `boardIds` / `boards` (FR-210) |
| `src/Services/Harmony.Api/Extensions/ServiceCollectionExtensions.cs` | modify | Register `IResourceAccessService` next to `IBoardService` |
| `src/Services/Harmony.Api/Filters/AccessRefusalFilter.cs` | new | 404/403/409 envelopes and the NFR-206 log entry |
| `src/Services/Harmony.Api/Program.cs` | modify | `AddControllersWithViews(o => o.Filters.Add<AccessRefusalFilter>())` |
| `src/Services/Harmony.Api/Services/CurrentUserService.cs` | modify | `IsInternalCall` |
| `src/Services/Harmony.Api/Controllers/Management/BoardController.cs`, `SprintsController.cs` | modify | Copy route IDs (FR-206) |
| `src/Web/Harmony.Client.Infrastructure/Extensions/ResultExtensions.cs` | modify | FR-251: empty or non-envelope bodies become a failed result with a generic message |
| `src/Web/Harmony.Client/Pages/Management/Board.razor.cs` | modify | FR-250: lock view for `UnauthorisedAccess` and `NotFound`; no `Messages[0]` on an empty list |
| `tests/Harmony.Application.UnitTests/Authorization/AccessLevelsTests.cs`, `ResourceAuthorizerTests.cs`, `ResourceAuthorizationBehaviorTests.cs`, `RequestDeclarationTests.cs`, `UndeclaredRequests.cs`, `ExemptIds.cs` | new | Decision table, authorizer, step, NFR-202 guards |
| `tests/Harmony.Infrastructure.IntegrationTests/Services/ResourceAccessServiceTests.cs`, `Repositories/WorkspaceMemberRemovalTests.cs` | new | Resolution and facts per kind; cascade, last-Admin counts (both providers) |
| `tests/Harmony.Infrastructure.IntegrationTests/Services/BoardServiceAccessTests.cs` | modify | FR-252 test renamed and inverted |
| `tests/Harmony.Infrastructure.IntegrationTests/Harness/ServiceFactory.cs` | modify | `ResourceAccessService`, repositories |
| `tests/Harmony.Api.IntegrationTests/Authorization/authorization-matrix.md` | modify | `access=` on 80 lines (T2); `gap R-08` → `refused` per area, baseline to 0 (T5 to T8); legend |
| `.../Authorization/MatrixFile.cs`, `MatrixFileTests.cs`, `MatrixCheckTests.cs`, `MatrixRowsTests.cs`, `RequestBuilderTests.cs` | modify | `access=` parse rules; synthetic resource lines gain `access=` |
| `.../Authorization/RowVerdict.cs`, `MatrixRows.cs`, `RowRunner.cs`, `RowVerdictTests.cs` | modify | Five role rules: `Rule.Observer`, `PublicReader`, `WorkspaceInsider`, `BoardMember`, `WorkspaceMember`; `JudgeRole`; rows per rule from `access=` |
| `.../Authorization/ObserverMatrixTests.cs`, `PublicReaderMatrixTests.cs`, `WorkspaceInsiderMatrixTests.cs`, `BoardMemberMatrixTests.cs`, `WorkspaceMemberMatrixTests.cs`, `RoleRuleRunner.cs` | new | One class per rule so that xUnit runs them in parallel (NFR-204) |
| `.../Authorization/NonMemberMatrixTests.cs` | modify | FR-201, FR-202, FR-217 tags; the refused theory also asserts 404 |
| `.../Harness/Fixtures.cs` | modify | `FixtureOptions` (Visibility, board members with roles, workspace members, comment author, retrospective board); today's overload unchanged |
| `.../Harness/ApiTestHost.cs` | modify | Harness users Observer, BoardMember, WorkspaceInsider, PublicReader; `CapturedLogs`; `CommandCounter` |
| `.../Harness/HarmonyApiFactory.cs` | modify | `services.ConfigureDbContext<HarmonyContext>(o => o.AddInterceptors(counter))` and a capturing `ILoggerProvider`, both test-only (`ProviderSetupParityTests` reads host sources only) |
| `.../Harness/FixtureSnapshot.cs`, `CommandCounter.cs`, `CapturedLogs.cs` | new | FR-214, NFR-203, NFR-206 |
| `.../Membership/HiddenAndForbiddenTests.cs`, `OwningBoardTests.cs`, `SearchVisibilityTests.cs`, `CreationTests.cs`, `InternalCallTests.cs`, `BoardMembersTests.cs`, `CommentAuthorTests.cs`, `WorkspaceManagementTests.cs`, `AccessChangeTests.cs`, `AccessQueryCountTests.cs` | new | The FRs outside the matrix |
| `docs/features/27-.../spec.md` | modify | Approval and concerns (hand-over); *Expected sizes* if a count differs |
| `docs/features/22-api-authorization-matrix/spec.md` | modify | NFR-001: dated note, 8 minutes (concern 9) |
| `docs/architecture/overview.md`, `docs/roadmap.md`, `AGENTS.md` | modify | NFR-210 |
| `c:\repos\harmony-docs\guide\boards\members.md`, `guide\workspaces\members.md`, `guide\boards\cards\assign-members.md`, `guide\kanban.md`, `guide\scrum\create.md`, `overview\features.md` | modify | NFR-210, separate PR (concern 10) |

**Shared hot spots:**
- `Program.cs` and the Api's `ServiceCollectionExtensions.cs`: R-09 to R-11 change startup too.
- `authorization-matrix.md`: every line changes, so merge before R-10 or R-24 edits it.
- `ResultCode.cs` (R-24).
- `ICurrentUserService` (R-09).

There is no `Directory.Packages.props` change, no migration and no `Protos/` change.

## Tasks

Tasks run in order. `[P]` marks a task that shares no file with another `[P]` task: T1 and T2 can run in parallel.

Each task starts with a failing test, and its commit ticks its box here. Commits use `test:`, `feat:`, `fix:`, `refactor:` or `docs:`, with the footer `Refs #27`.

- [x] **T1** [P] Shared contracts and the access-level decision
  - Covers: FR-204 and FR-205 (decision), the Definitions' access-level order, NFR-205 (codes).
  - Files: `ResultCode.cs`; `Authorization/RequiredAccess.cs`, `ResourceKind.cs`, `AccessLevel.cs`, `AccessLevels.cs`, `BoardAccessFacts.cs`, `WorkspaceAccessFacts.cs`, `IResourceRequest.cs`, `IResourceDeclaration.cs`; `AccessLevelsTests.cs`.
  - Red first: `AccessLevelsTests.Decide_*`, one row per case:
    - board role wins over workspace membership: Observer on a Workspace board → Observer;
    - workspace member on a Workspace or Public board → Member;
    - workspace member on a Private board → None;
    - outsider on a Public board → PublicReader;
    - outsider elsewhere → None;
    - the creator without a membership row counts as a workspace member.
  - Each row is tagged FR-204 or FR-205.
  - Proof: `AccessLevelsTests` (pure).
- [x] **T2** [P] Matrix states the required access (FR-260)
  - Covers: FR-260.
  - Files: `MatrixFile.cs`, `authorization-matrix.md` (legend plus `access=` on all 80 lines per *Decisions*), `MatrixFileTests.cs`, `MatrixCheckTests.cs`, `MatrixRowsTests.cs`, `RequestBuilderTests.cs`.
  - Red first:
    - `MatrixFileTests.Parse_ResourceLineWithoutAccess_FailsNamingLine`
    - `Parse_UnknownAccess_FailsNamingLine` (`write`)
    - `Parse_AccessOnOtherScope_FailsNamingLine`
    - `Parse_ResourceLine_ReadsAccessOutsideBindings`
    - `MatrixFile_Counts_PerRequiredAccess` (23/43/3/6/5)
  - Proof: the pure tests; `MatrixCheckTests.TestHostAndMatrixFile_AreConsistent` stays green.
- [x] **T3** Owning-board resolution and access facts in the data layer
  - Covers: FR-206 (resolution), FR-209 (parent), FR-252, and the backlog checklist case from *Components*.
  - Files: `IResourceAccessService.cs`, `ResourceAccessService.cs`, the Api's `ServiceCollectionExtensions.cs` (registration), `BoardService.cs`, `ServiceFactory.cs`, `ResourceAccessServiceTests.cs`, `BoardServiceAccessTests.cs`.
  - Red first (`[BothProviders]`):
    - `ResourceAccessServiceTests.GetOwningBoard_EachKind_ReturnsItsBoard`: list, card on a list, backlog card, child card, checklist and checklist item on a backlog card, comment, attachment, link (source), label, issue type, sprint.
    - `GetOwningBoard_UnknownId_ReturnsNull`
    - `GetOwningBoards_ManyCards_MapsEachIdAndOmitsUnknown`
    - `GetBoardAccess_RetrospectiveBoard_ReturnsParentBoardId`
    - `GetBoardAccess_InactiveWorkspace_StillResolves`
    - `GetBoardAccess_MemberAndWorkspaceFacts_AreRead`
    - `GetWorkspaceAccess_CreatorAndMember_AreRead`
    - `BoardServiceAccessTests.HasUserAccessToBoard_UnknownBoard_ReturnsFalse`, renamed from `..._Throws_KnownIssue`, tagged FR-031 and FR-252.
  - Proof: the integration test command filtered to FR-206, FR-209 and FR-252.
- [x] **T4** The authorization step, refusal mapping and internal-call detection (no request declared yet)
  - Covers: FR-215 (mechanism), FR-216 (mechanism), NFR-206 (mechanism), FR-207, FR-208, FR-209, FR-220 to FR-223, FR-230 (decision table).
  - Files: `ResourceAuthorizer.cs`, `AccessDecision.cs`, `ResourceAuthorizationBehavior.cs`, `ResourceAuthorizationContext.cs`, `AccessRefusedException.cs`, `ICurrentUserService.cs`, Application `ServiceCollectionExtensions.cs`, `BaseBoardCommand.cs`, `CurrentUserService.cs`, `AccessRefusalFilter.cs`, `Program.cs`, `ResourceAuthorizerTests.cs`, `ResourceAuthorizationBehaviorTests.cs`, `RequestDeclarationTests.cs` (ID-property test only), `ExemptIds.cs`, `InternalCallTests.cs`.
  - Red first, in `ResourceAuthorizerTests` (NSubstitute `IResourceAccessService`):
    - `Authorize_RequiredAccessByLevel_AllowsHidesOrForbids`: the full table of 5 required accesses × levels.
    - `Authorize_UnknownPrimary_IsHidden`, `Authorize_UnparsableStringId_IsHidden`
    - `Authorize_SameBoardItemOnOtherBoard_IsHidden` (FR-207)
    - `Authorize_UnknownIdInList_IsHidden`
    - `Authorize_VisibleOnlyTarget_*` (FR-208)
    - `Authorize_RetrospectiveBoard_UsesParentLevelButWritesOwnBoard` (FR-209)
    - `Authorize_Allowed_WritesOwningBoard` (FR-206)
    - `Authorize_OptionalPrimaryAbsent_Allows`
  - Red first, in `ResourceAuthorizationBehaviorTests`:
    - `Handle_InternalCall_SkipsCheck` (FR-215)
    - `Handle_NestedRequest_SkipsCheck`
    - `Handle_UndeclaredRequest_PassesThrough`
    - `Handle_Refused_ThrowsAndHandlerNotCalled` (FR-214)
    - `Handle_TrustedHeaderOnly_StillChecked` (FR-216), with `IsTrustedClientRequest` true and `IsInternalCall` false.
  - Guard, green before and after: `InternalCallTests.AddUserCard_GrpcWithoutLogin_AddsOutsiderToCardAndBoard` (FR-215 scenario 1). It calls `UserCardService/AddUserCard` through `api.CreateGrpcChannel()`, as `GrpcAnonymousTests` does.
  - `RequestDeclarationTests.EveryIdProperty_IsDeclaredOrExempt` and `ExemptIds.cs` land here. The test has nothing to check yet, but it checks every declaration from T5 to T7 as it is added: a T5 to T7 commit that misses an ID fails the plain test command.
  - `AccessRefusalFilter` maps only `AccessRefusedException` in this task. The result-code mapping lands in T6 (*Decisions*, refusal transport).
  - **Early check (riskiest mechanism):** with the behaviour and filter registered and no request declared, the whole Api test command and the test command must stay green, with the matrix untouched. That proves registration alone changes nothing.
  - Proof: the unit tests and the Api test command.
- [x] **T5** US1, workspaces and board creation
  - Covers: FR-201, FR-203, FR-212, FR-213, NFR-205 (not-found body), NFR-206.
  - Files:
    - The 11 request types in *Per-request declarations* (T5). The rename command's class is `RenameWorkspaceStatusCommand`.
    - `authorization-matrix.md`: the 11 Workspace and `POST api/Board` lines go from `gap R-08` to `refused`; baseline 80 → 69.
    - `HiddenAndForbiddenTests.cs`, `CreationTests.cs`; `ApiTestHost.cs` and `HarmonyApiFactory.cs` (`CapturedLogs` only).
  - Red first:
    - The 11 lines' non-member rows, refused.
    - `HiddenAndForbiddenTests.WorkspaceMembers_NonMember_Returns404`
    - `AddWorkspaceMember_NonMemberAddsSelf_Returns404AndMembersUnchanged`
    - `WorkspaceRequests_RandomId_Returns404WithNotFoundBody` (FR-203, NFR-205)
    - `Refusal_Logged_OnceAtInformationWithoutPersonalData` (NFR-206): user ID, request type, kind, ID, required access, 404; no email.
    - `CreationTests.CreateBoard_NonMember_Returns404` (FR-201, FR-212)
    - `CreateWorkspace_RandomId_Returns404AndCreatesNothing` (FR-213; today it creates a workspace)
  - Guards (green today, kept green):
    - `CreationTests.CreateBoard_WorkspaceMemberNotCreator_CreatesBoardWithCallerOnlyAdmin` (FR-212)
    - `CreateWorkspace_NoId_CreatesWithCallerCreatorAndOnlyMember` (FR-213)
  - Proof: the Api test command filtered to FR-201, FR-203, FR-212, FR-213, NFR-206; `TestHostAndMatrixFile_AreConsistent` (baseline 69).
- [x] **T6** US1, boards, lists, sprints and retrospectives
  - Covers: FR-202, FR-206, FR-207 (board-level lists), FR-209, FR-214 (refused with no side effects).
  - Request types: the 31 in *Per-request declarations* (T6). The board member commands are declared only; their rules land in T9.
  - Code changes:
    - `BoardController.cs` and `SprintsController.cs` copy route IDs. `/positions` is renamed to `id`, and `members/{userId}/status` gains `userId`.
    - The access checks are removed from `GetBoardHandler.cs` and `LoadBoardListHandler.cs`, and `CacheKeys.BoardMemberAccess` is removed.
    - `AccessRefusalFilter` gains the result-code mapping.
    - The `CreateOrEditWorkspaceCommandHandler.cs` defence: an ID that names no active workspace returns `NotFound` instead of creating one.
  - Matrix: 31 lines. `gap R-08` → `refused`; baseline 69 → 38.
  - Tests: `OwningBoardTests.cs`, `CreationTests.cs`, and `Fixtures.cs` (`FixtureOptions` with retrospective board).
  - Red first:
    - The 31 non-member rows.
    - `OwningBoardTests.StartSprint_BodyBoardOfOtherBoard_StartsOwnSprint` (FR-206 scenario 3).
    - `MoveCardsToSprint_OneCardFromOtherBoard_Returns404AndMovesNothing`, `EditSprint_SprintOfOtherBoard_Returns404AndSprintUnchanged`, `CreateSprintIssue_ListOfOtherBoard_Returns404` (FR-207).
    - `Retrospective_NoParentAccess_Returns404`, `Retrospective_ParentAdmin_ReadsMembers` (FR-209). The Observer part needs T10's Observer user, so the retrospective fixture option lands here and the Observer assertions land in T10.
    - `CreationTests.CreateWorkspace_ArchivedWorkspaceId_Returns404AndCreatesNothing` (FR-213 defence).
  - Proof: the Api test command filtered to FR-202, FR-206, FR-207, FR-209, FR-213; baseline 38.
- [x] **T7** US1, cards, checklists, comments, labels, links and files
  - Covers: FR-202, FR-203, FR-206, FR-207, FR-208, FR-216.
  - Request types: the 36 in *Per-request declarations* (T7). Note the property names that name another kind: `UpdateCheckListTitleCommand.ListId` is a checklist, and `UpdateListItem*Command.ListItemId` is a checklist item.
  - Matrix: 36 lines (all `resource` lines under `api/Cards` except `GET api/Cards/search`, plus `api/CheckListItems`, `api/CheckLists`, `api/Comments`, `api/Files`, `api/Labels` and `api/Links`); baseline 38 → 2.
  - Tests: `OwningBoardTests.cs`, `HiddenAndForbiddenTests.cs`.
  - Red first:
    - The 36 non-member rows.
    - `OwningBoardTests.CreateBacklog_IssueTypeOfOtherBoard_Returns404AndCreatesNothing`, `CreateChildIssue_ListOfOtherBoard_Returns404`, `CheckItem_CardOfOtherBoard_Returns404` (FR-207 on the declarations the review found).
    - `HiddenAndForbiddenTests.UpdateTitle_NonMemberPrivateCard_Returns404AndTitleUnchanged` (FR-202).
    - `UpdateTitle_OwnerRandomCard_Returns404NotFoundBody` (FR-203, today 500).
    - `TrustedHeader_NonMember_Returns404` (FR-216: `POST api/Cards/{id}/members`, `DELETE api/Links/{id}`).
    - `OwningBoardTests.UpdateTitle_BodyBoardIsCallersBoard_OtherBoardsCard_Returns404` and `UpdateTitle_BodyBoardOfOtherBoard_ChangesOwnCardAndSignalsOwnBoard` (FR-206).
    - `MoveCard_ListOnOtherBoard_Returns404AndCardStays`, plus rows for an issue type, sprint or label from another board (FR-207).
    - `CreateLink_TargetOnInvisibleBoard_Returns404WithoutTargetDetails`, `CreateLink_TargetOnObservedBoard_Links` (FR-208).
  - Proof: filtered to FR-202, FR-203, FR-206 to FR-208, FR-216.
- [x] **T8** US1, search and board lists, and closing the last gaps
  - Covers: FR-210, FR-211, FR-217, NFR-202.
  - Files: `SearchCardsQuery`, `AdvancedSearchCommand` (optional board; `ListId` not declared), `AdvancedSearchCommandHandler.cs`, `SearchCardsHandler.cs`, `ICardService.cs`, `CardService.cs`, `DatabaseSearchService.cs`, `GetWorkspaceBoardsHandler.cs`; matrix (`POST api/Search/advanced` and `GET api/Cards/search`, baseline 2 → 0); `NonMemberMatrixTests.cs`; `SearchVisibilityTests.cs`; `RequestDeclarationTests.cs`, `UndeclaredRequests.cs`, `ExemptIds.cs`.
  - Red first:
    - `SearchVisibilityTests.GlobalSearch_NeedleOnInvisibleBoard_ReturnsOnlyVisible`
    - `AdvancedSearch_NoBoard_ReturnsOnlyVisible`
    - `CardsSearch_OwnBoard_ExcludesPrivateBoardsCallerIsNotOn`
    - `AdvancedSearchAndCardsSearch_InvisibleBoard_Returns404` (FR-210)
    - `WorkspaceBoards_Insider_ReturnsWorkspaceAndPublicNotPrivate` on `GET api/Workspace/{id}/boards`, red today (FR-211). The same assertion on `GET api/Workspace/{id}` is a guard: `LoadWorkspaceHandler` already filters through `GetUserBoards`.
    - `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` and `ListedInternalOrSelf_NotSentAsResourceByControllers` (NFR-202). They fail first naming every undeclared type, and then `UndeclaredRequests` is filled with the reviewed types. (`EveryIdProperty_IsDeclaredOrExempt` has been in place since T4.)
    - `NonMemberMatrixTests`: the refused theory gains FR-201, FR-202 and FR-217 tags and `run.NonMember.Status.ShouldBe(404)`.
  - Proof:
    - The Api test command: 80 non-member rows refused with 404, the known-gap theory yields its placeholder, and the baseline is 0.
    - The test command (NFR-202).
- [x] **T9** US2, board Admins manage members; the creator manages the workspace
  - Covers: FR-223 (self-promotion), FR-224, FR-225, FR-226, FR-230, FR-231, FR-232, FR-233, FR-234, FR-214 (409 publishes nothing), NFR-205 (bodies).
  - Files: `AddUserBoardCommandHandler.cs`, `RemoveUserBoardCommandHandler.cs`, `UpdateUserBoardAccessCommandHandler.cs`, `AddUserCardCommandHandler.cs`, `RemoveWorkspaceMemberCommandHandler.cs`, `IUserBoardRepository.cs`, `IUserWorkspaceRepository.cs`, `UserBoardRepository.cs`, `UserWorkspaceRepository.cs`, `WorkspaceMemberRemovalTests.cs`; the harness (`ApiTestHost.cs` users, `Fixtures.cs` member options, `RowVerdict.cs`, `MatrixRows.cs`, `RowRunner.cs`, `RoleRuleRunner.cs`, `FixtureSnapshot.cs`, `RowVerdictTests.cs`, `MatrixRowsTests.cs`); `BoardMemberMatrixTests.cs`, `WorkspaceMemberMatrixTests.cs`, `BoardMembersTests.cs`, `WorkspaceManagementTests.cs`.
  - Harness first, pure and green:
    - `RowVerdictTests.Role_*`: Allowed means anything but 401, 403, 404, 405 or not reached; Forbidden means 403 only, with an owner request that is not 401, 403 or 404.
    - `MatrixRowsTests.RoleRows_PerRuleCountsMatchSpec` (69/69/69/46/11).
    - Each role row runs on a fresh fixture with the rule's visibility and memberships. The comment author is the row's user, so FR-227 does not refuse allowed comment rows. The owner's own fixture always has the owner as comment author, so owner requests on the comment lines are never refused (`RowVerdict.OwnerInconclusive`).
    - Forbidden rows also run the owner request on its own fixture, and assert FR-214: snapshot equal, no publisher message naming the fixture's IDs, and for `POST api/Files` the file count unchanged.
  - Red first:
    - `BoardMemberMatrixTests` (46 rows: 43 change let in, 3 board-admin 403; FR-223).
    - `WorkspaceMemberMatrixTests` (11 rows: 6 let in, 5 403; FR-212, FR-230).
    - `BoardMembersTests.SetStatus_MemberPromotesSelf_Returns403AndStaysMember`
    - `AddMember_AdminAddsWorkspaceMember_AsObserverThenMemberThenRemoves` (FR-224)
    - `AddMember_AdminAddsOutsider_Returns403AskCreatorBodyAndAddsNobody` (FR-224, NFR-205)
    - `LastAdmin_DemoteOrRemove_Returns409AndStaysAdmin`, `SecondAdmin_DemoteOrRemove_Succeeds` (FR-225)
    - `AddCardMember_MemberAddsObserver_AddsToCard`
    - `AddCardMember_MemberAddsWorkspaceMemberWithoutAccess_Returns403BoardAdminBody`
    - `AddCardMember_AdminAddsWorkspaceMember_AddsToCardAndBoardAsMember`
    - `AddCardMember_AdminAddsOutsider_Returns403` (FR-226)
    - `AddCardMember_InsiderAddsSelfOnWorkspaceBoard_AddsToCardOnlyAndReturns200` (FR-226, FR-205). Today this would store the card member and then fail with 500 at `AddUserCardCommandHandler.cs:122`, which the matrix would count as "let in". The added user's level comes from `AccessLevels.Decide`, not from a `UserBoards` row.
    - `WorkspaceManagementTests.Creator_AddRemoveRenameStatusEdit_AllStored` (FR-231)
    - `RemoveMember_Creator_Returns409AndStays` (FR-232)
    - `RemoveMember_ObserverAndMemberOnTwoBoards_RemovesBoardMembershipsAndLoadsGet404` (FR-233)
    - `RemoveMember_OnlyAdminOfOneBoard_Returns409OneBoardNoNameKeepsMemberships` (FR-234)
    - `Conflicts_PublishNothing` (FR-214, for FR-225, FR-232 and FR-234)
    - `WorkspaceMemberRemovalTests` (`[BothProviders]`): `RemoveMemberWithBoardMemberships_RemovesOnlyThatWorkspacesBoards`, `CountBoardsWithOnlyAdmin_*`, `CountAdmins_*`
  - `InternalCallTests` (T4) stays green.
  - Proof: filtered to FR-223 to FR-226 and FR-230 to FR-234; the integration test command filtered to FR-233 and FR-234.
- [x] **T10** US3, Observers and public readers only read; comment authors
  - Covers: FR-204, FR-205, FR-220, FR-221, FR-222, FR-223 (other callers), FR-227, FR-214 (refused rows), FR-209 (Observer 403 part).
  - Files: `UpdateCommentCommandHandler.cs`, `DeleteCommentCommandHandler.cs`, `ObserverMatrixTests.cs`, `PublicReaderMatrixTests.cs`, `WorkspaceInsiderMatrixTests.cs`, `CommentAuthorTests.cs`, `OwningBoardTests.cs` (FR-209 403), `HiddenAndForbiddenTests.cs` (Workspace and Public scenarios).
  - Red first:
    - `ObserverMatrixTests` (69 rows; `change` and `board-admin` 403 are red today; FR-220, FR-222, FR-223).
    - `PublicReaderMatrixTests` on Public fixtures (69 rows; FR-204, FR-221, FR-223).
    - `WorkspaceInsiderMatrixTests` on Workspace fixtures (69 rows; `read` and `change` let in, `board-admin` 403; FR-205, FR-223).
    - `RoleRead_LoadAndGetCard_BodyEqualsBoardMembers`: Observer, public reader and insider × `POST load` and `GET api/Cards/{id}`; the fixture also has the Board Member user (FR-204, FR-205, FR-222).
    - `HiddenAndForbiddenTests.WorkspaceBoard_ExplicitObserverRole_Returns403OnTitle` and `PublicBoardInOwnWorkspace_Insider_ChangesTitle` (FR-205).
    - `CommentAuthorTests.AdminEditsOrDeletesOthersComment_Returns403Unchanged`, `ObserverEditsOwnComment_Returns403`, `RemovedFromPrivateBoard_EditsOwnComment_Returns404` (FR-227).
    - `OwningBoardTests.Retrospective_ObserverOnParent_CreateCard_Returns403` (FR-209).
  - Proof: filtered to FR-204, FR-205, FR-220 to FR-223, FR-227.
- [x] **T11** US4, access changes apply on the next request
  - Covers: FR-240, FR-241, FR-242, FR-243, NFR-203 (cache clearing).
  - Files: `AddUserBoardCommandHandler.cs`, `RemoveUserBoardCommandHandler.cs`, `UpdateUserBoardAccessCommandHandler.cs`, `AddUserCardCommandHandler.cs`, `RemoveWorkspaceMemberCommandHandler.cs` (`ICacheService.RemoveAsync(CacheKeys.BoardMembers(...))`); `AccessChangeTests.cs`.
  - Red first: `AccessChangeTests.MembersLists_AfterAddAndRoleChange_ShowBothOnNextRead` (FR-243), which is red because of the 5-minute `board-members-*` cache.
  - Guards, green because there is no access cache:
    - `RemovedBoardMember_NextLoad_Returns404`
    - `RemovedFromWorkspaceBoardButStillWorkspaceMember_NextChange_IsLetIn` (FR-240)
    - `MadeObserver_NextChange_Returns403` (FR-241)
    - `RemovedFromWorkspace_NextLoad_Returns404` (FR-242)
  - Proof: filtered to FR-240 to FR-243.
- [x] **T12** Performance: queries added by the check
  - Covers: NFR-203.
  - Files: `CommandCounter.cs`, `HarmonyApiFactory.cs`, `AccessQueryCountTests.cs`.
  - Test: `AccessQueryCountTests.Authorize_<Request>_AddsAtMost<N>Commands` for three cases. Each resolves `IResourceAuthorizer` in a scope, counts commands through `AsyncLocal`, and calls it with the owner's ID:
    - `GetBoardQuery`: at most 3;
    - `UpdateListItemCheckedCommand` (item plus card): at most 4;
    - `MoveToSprintCommand` with 2 cards (board, sprint, list, cards): at most 6.
  - If a count is over, the resolution query is merged (for example, all cards in one `IN` query) before moving on.
  - Proof: filtered to NFR-203.
- [x] **T13** Client and documentation
  - Covers: FR-250, FR-251 (code), NFR-210.
  - Files: `ResultExtensions.cs`, `Board.razor.cs`; `overview.md`, `roadmap.md`, `AGENTS.md`, the matrix legend, spec #22 NFR-001 note; the harmony-docs pages (branch `feature/27-board-roles`, PR linked to #28, not merged; concern 10).
  - The overview gets:
    - the membership rules and the access-level order;
    - NFR-201's list;
    - the internal-call exception;
    - concerns 2, 7, 8 and 15, including that several Api instances need Redis;
    - Known issues: the 80 gaps are replaced, and the R-03 unknown-board defect is removed.
  - The roadmap gets:
    - R-08 done;
    - the known-defect line;
    - notes on R-24 (concern 4), R-10 and R-30;
    - new items for concerns 6, 7, 8 and 12.
  - `AGENTS.md`: the Api filter note names FR-201 to FR-260.
  - Proof: `dotnet build` compiles the client; the links resolve.
- [x] **T14** Verification and smoke run (`/sdlc-verify`)
  - Covers: NFR-204, NFR-207, NFR-208, NFR-209, and FR-250, FR-251, FR-260 (local).
  - Local checks:
    - FR-260: remove one `access=` and change one to `write`; the matrix fails and names the line each time.
  - Smoke run (`dotnet run --project src/Aspire/Harmony.AppHost`), per NFR-207:
    - a Member moves a card, comments, and starts and completes a sprint;
    - the Member then sets a sprint filter and opens another board, which loads (stale filters are not declared);
    - an Observer opens the board and gets a snackbar when moving a card;
    - an outsider opens a Public board and is refused on a change;
    - a non-member sees the lock view (FR-250);
    - stopping the Api from the dashboard shows the generic snackbar (FR-251);
    - the dashboard shows no failed gRPC call.
  - NFR-204: the CI Api step takes at most 8 minutes; record it.
  - The PR's upgrade notes include the boards-without-Admin query (concern 6).

### Existing tests that change

| Test | Change | Listed in NFR-209 |
|---|---|---|
| `NonMemberMatrixTests` (80 rows) | Known-gap rows become refused rows; FR-201, FR-202 and FR-217 tags; the refused theory also asserts 404 | yes; the 404 assertion is a tightening, recorded here |
| `BoardServiceAccessTests.HasUserAccessToBoard_UnknownBoard_Throws_KnownIssue` | Renamed `..._ReturnsFalse`, expects `false`, adds FR-252 | yes |
| `MatrixFileTests`, `MatrixCheckTests`, `MatrixRowsTests`, `RequestBuilderTests` synthetic resource lines | Gain `access=` | yes (FR-260) |
| `MatrixRowsTests` known-gap count assertions | 80 → 0 per T5 to T8 | yes (FR-041) |

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-201 | T5, T8 | Non-member rows (Workspace lines); `HiddenAndForbiddenTests.WorkspaceMembers_NonMember_Returns404`, `AddWorkspaceMember_NonMemberAddsSelf_*` |
| FR-202 | T6, T7, T8 | Non-member rows; `UpdateTitle_NonMemberPrivateCard_Returns404AndTitleUnchanged` |
| FR-203 | T4, T5, T7 | `ResourceAuthorizerTests.Authorize_UnknownPrimary_IsHidden`; `WorkspaceRequests_RandomId_*`, `UpdateTitle_OwnerRandomCard_*` |
| FR-204 | T1, T10 | `AccessLevelsTests`; `PublicReaderMatrixTests` read rows; `RoleRead_LoadAndGetCard_*` |
| FR-205 | T1, T10 | `AccessLevelsTests`; `WorkspaceInsiderMatrixTests`; `WorkspaceBoard_ExplicitObserverRole_*`, `PublicBoardInOwnWorkspace_*` |
| FR-206 | T3, T4, T6, T7 | `ResourceAccessServiceTests.GetOwningBoard_*`; `Authorize_Allowed_WritesOwningBoard`; `OwningBoardTests.StartSprint_*`, `UpdateTitle_Body*` |
| FR-207 | T4, T6, T7 | `Authorize_SameBoardItemOnOtherBoard_IsHidden`; `MoveCard_ListOnOtherBoard_*`, `MoveCardsToSprint_OneCardFromOtherBoard_*` |
| FR-208 | T4, T7 | `Authorize_VisibleOnlyTarget_*`; `CreateLink_*` |
| FR-209 | T3, T4, T6, T10 | `GetBoardAccess_RetrospectiveBoard_*`; `Authorize_RetrospectiveBoard_*`; `OwningBoardTests.Retrospective_*` |
| FR-210 | T8 | `SearchVisibilityTests.*Search*` |
| FR-211 | T8 | `WorkspaceBoards_Insider_*` |
| FR-212 | T5, T9 | `CreationTests.CreateBoard_*`; `WorkspaceMemberMatrixTests` |
| FR-213 | T5, T6 | `CreateWorkspace_NoId_*`, `CreateWorkspace_RandomId_*`, `CreateWorkspace_ArchivedWorkspaceId_*` |
| FR-214 | T4, T9, T10 | `Handle_Refused_ThrowsAndHandlerNotCalled`; snapshot, publisher and files assertions in every forbidden role row; `Conflicts_PublishNothing` |
| FR-215 | T4 | `InternalCallTests.AddUserCard_GrpcWithoutLogin_*`; `Handle_InternalCall_SkipsCheck`; spec #25 FR-104/105 tests |
| FR-216 | T4, T7 | `Handle_TrustedHeaderOnly_StillChecked`; `TrustedHeader_NonMember_Returns404` |
| FR-217 | T8 | `NonMemberMatrixTests` (80 rows, 404); `TestHostAndMatrixFile_AreConsistent` (baseline 0) |
| FR-220 | T4, T10 | `Authorize_RequiredAccessByLevel_*`; `ObserverMatrixTests` change rows |
| FR-221 | T10 | `PublicReaderMatrixTests` change rows |
| FR-222 | T10 | `ObserverMatrixTests` read rows; `RoleRead_*` |
| FR-223 | T9, T10 | `BoardMemberMatrixTests`, board-admin rows of the other rules; `SetStatus_MemberPromotesSelf_*` |
| FR-224 | T9 | `BoardMembersTests.AddMember_*` |
| FR-225 | T9 | `LastAdmin_*`, `SecondAdmin_*` |
| FR-226 | T9 | `AddCardMember_*` |
| FR-227 | T10 | `CommentAuthorTests.*` |
| FR-230 | T4, T9 | `Authorize_RequiredAccessByLevel_*`; `WorkspaceMemberMatrixTests` creator rows |
| FR-231 | T9 | `Creator_AddRemoveRenameStatusEdit_AllStored` |
| FR-232 | T9 | `RemoveMember_Creator_*` |
| FR-233 | T9 | `RemoveMember_ObserverAndMemberOnTwoBoards_*`; `WorkspaceMemberRemovalTests` |
| FR-234 | T9 | `RemoveMember_OnlyAdminOfOneBoard_*`; `CountBoardsWithOnlyAdmin_*` |
| FR-240 | T11 | `RemovedBoardMember_NextLoad_*`, `RemovedFromWorkspaceBoardButStillWorkspaceMember_*` |
| FR-241 | T11 | `MadeObserver_NextChange_Returns403` |
| FR-242 | T11 | `RemovedFromWorkspace_NextLoad_Returns404` |
| FR-243 | T11 | `MembersLists_AfterAddAndRoleChange_*` |
| FR-250 | T13, T14 | Smoke run (recorded in PR) |
| FR-251 | T13, T14 | Smoke run (recorded in PR) |
| FR-252 | T3 | `BoardServiceAccessTests.HasUserAccessToBoard_UnknownBoard_ReturnsFalse` |
| FR-260 | T2, T14 | `MatrixFileTests.Parse_*Access*`; local check |
| NFR-201 | T8, T13 | All matrix rules plus `RequestDeclarationTests`; the overview list |
| NFR-202 | T4, T8 | `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed`, `ListedInternalOrSelf_NotSentAsResourceByControllers`, `EveryIdProperty_IsDeclaredOrExempt` |
| NFR-203 | T11, T12 | `AccessQueryCountTests.*`; `MembersLists_AfterAddAndRoleChange_*` |
| NFR-204 | T14 | CI Api step duration |
| NFR-205 | T5, T7, T9 | Not-found, forbidden, ask-creator, board-Admin and conflict bodies asserted once each |
| NFR-206 | T5 | `HiddenAndForbiddenTests.Refusal_Logged_OnceAtInformationWithoutPersonalData` |
| NFR-207 | T14 | Smoke run |
| NFR-208 | T14 | Build and format commands |
| NFR-209 | T14 | All three test commands |
| NFR-210 | T13 | Review of the changed docs and the harmony-docs PR |

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **A client flow breaks** because a request carries an ID from another board that the step now refuses. For example, the board page keeps the previous board's sprint, issue-type and list filters (`Board.razor.cs:51-62`), and advanced search keeps a stale list (`AdvancedSearchModal.razor.cs:74-79`). | Medium / high | Filters that the query already limits to the board are not declared (*Per-request declarations*). The review found that the client sends no `Guid.Empty` for any declared optional ID: `MoveCard.ListId` is null, and `CompleteSprint` turns its placeholders into null. `SameBoard` ignores null. The NFR-207 smoke run switches between two boards with a sprint filter set. |
| **A missing same-board declaration** lets a handler write to another board by a body ID, as the review found for `CreateEditSprint.SprintId` and `CreateBacklog.IssueType.Id` | Medium / critical | `RequestDeclarationTests.EveryIdProperty_IsDeclaredOrExempt` from T4 on; each exemption needs a reason; FR-207 Api tests for the riskiest ones (T6, T7). |
| **The step skips too much:** the nested-request flag leaks across sends, or the internal-call detection fires for REST | Low / critical | The flag is set only for the outer request's duration and is scoped to the request. `Handle_NestedRequest_SkipsCheck` and `Handle_TrustedHeaderOnly_StillChecked`; FR-216 Api test; every matrix rule exercises the outer path. |
| **The early check (T4) shows behaviour changes** although nothing is declared | Low / medium | T4 maps only the new exception. `GetBoardHandler`'s existing `UnauthorisedAccess` result would turn the `load` known-gap row into a refusal, so the result-code mapping lands in T6, together with that check's removal and the line's flip. |
| **Handlers that used `request.BoardId` from the body** for other purposes (Algolia index name, summaries) now get the owning board | Low / medium (a fix) | Intended (FR-206). `OwningBoardTests.UpdateTitle_BodyBoardOfOtherBoard_*` asserts the SignalR board. |
| **Role rows fail for handler reasons, not authorization:** comment author (FR-227), `members/status` demoting the last Admin, card member add rules | Medium / medium | Fixture comment author is the row's user; owner requests accept 409; FR-226 rules give Members access for users with an access level. Inconclusive rows name the status and body. |
| **Body-equality rows differ** for user-specific fields in `load` or `GET api/Cards/{id}` | Low / low | If a field is user-specific, compare the bodies after removing that field, and log it as a deviation. |
| **NFR-204, the run time:** 264 rows with about 420 fixtures | Medium / low | Five rule classes run in parallel; read rows use one fixture. Measure after T10 locally; if above 5 minutes locally, share one fixture between `read` rows of a rule (they change nothing). |
| **NFR-203 budget missed** for lists of IDs | Low / low | One `IN` query per declared list; T12 is the gate. |
| **Existing installations** with boards that have no Admin, and teams that relied on anyone managing members or on auto-add to workspaces | Medium / medium | Upgrade notes and query in the PR (concern 6); FR-205 keeps workspace members working on Workspace and Public boards. |
| **Data loss on revert** of FR-233's cascade | Low / medium | Rollback notes (concern 11). |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Attributes on request properties (`[Resource(Card)]`) instead of `IResourceRequest.Declare` | Cannot reach nested IDs (`IssueType.Id`) or instance-dependent access (`CreateOrEditWorkspaceCommand`), and cannot write the owning board back. |
| Returning a failed `TResponse` from the behaviour instead of throwing | `PaginatedResult<T>` has internal constructors and the response types are mixed; reflection-built failures are fragile. One exception type plus one filter is explicit. |
| Keep the 5-minute access cache and clear it on change | Clearing per (board, user) across the workspace cascade and visibility is error-prone, and with InMemory and several instances it goes stale (concern 15). 2-3 small queries are within NFR-203. |
| A `Required access` matrix column | Same information as `access=`, but adds an 8th cell to every line and synthetic test line; `access=` mirrors #25's `permission=`. |
| NFR-202 as an Api test mapping controller actions to request types | 26 actions build their request inside the action, so the mapping needs IL inspection or a list. Scanning all request types in the Application assembly is stricter and runs in the plain test command. |
| Checking each route `{id}` against the body for every controller | Belongs to R-24 (spec, *Out of scope*); only the Board and Sprints routes named by FR-206 are copied. |
| Running the step for gRPC with a "system" user | FR-215 and the ADR keep internal calls unchanged until R-09. |

## Migration and rollback

- **EF Core migration:** none. No schema change; roles, visibility and `Workspace.UserId` exist. The only data change is behavioural: FR-233 deletes `UserBoards` rows when a workspace member is removed.
- **Feature flag:** none (spec, *Rollout*).
- **Deploy:** Api and client together. harmony-docs PR merges when the release ships.
- **Rollback:** revert the merge commit and redeploy; revert the harmony-docs PR if merged. Board memberships removed by FR-233 while the feature was live are not restored (concern 11). Nothing else needs undoing.

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` - 0 errors, no more than 585 code warnings (`WARNING_BASELINE`), 90 NU1903.
- Test: `dotnet test --solution Harmony.slnx` - all green, none skipped.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` - all green.
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` - all green; non-member baseline 0; 80 non-member rows refused with 404; 264 role rows.
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit 0.
- Every FR and NFR has a passing test tagged `[Trait("Requirement", "<ID>")]`, or a recorded verification-only result (FR-250, FR-251, NFR-204, NFR-207 to NFR-210).
- Each of these filters runs more than 0 tests: FR-201, FR-215, FR-220, FR-233, FR-252, NFR-202, NFR-203.
- T14's local checks and smoke run are recorded in the PR.

## Found while planning

These came out of the plan review and are handled in the tasks above:
- `BoardController.UpdateBoardListsPositions` binds `boardId` from the query string, so it is `Guid.Empty` today (T6).
- `AddUserCardCommandHandler.cs:122` dereferences `userBoard.Board` and would fail for workspace-level access (T9).
- `LoadBoardListHandler` defines an access helper that nothing calls (T6 removes it).
- `CreateOrEditWorkspace` with an unknown or archived ID creates a new workspace (T5, T6).

Not in scope, for the product owner:
- The board page keeps sprint, issue-type and list filters across boards (`Board.razor.cs`), and advanced search keeps a stale list after the board changes. Both are harmless once the server limits filters to the board.

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-11-30 | T1 | `BoardAccessFacts` has a seventh field, `IsWorkspaceCreator`. `AccessLevels.Decide` then applies "the creator always counts as a workspace member" itself, so the T1 row for the creator tests the pure function, not the T3 query. T3's `GetBoardAccessAsync` fills it from `Workspace.UserId`. |
| 2026-11-30 | T1 | `IResourceDeclaration` has a `Primary(kind, string id)` overload. It serves the string ID of `CreateBoardCommand.WorkspaceId` from *How a request declares*: a value that does not parse names nothing (T4's `Authorize_UnparsableStringId_IsHidden`). |
| 2026-11-30 | T1 | One extra test file, `tests/Harmony.Application.UnitTests/Authorization/ResultCodeTests.cs` (NFR-205). It pins `NotFound = 3` and `Conflict = 4` and the existing numbers, so the `ResultCode` change had a failing test first. |
| 2026-11-30 | T2 | `MatrixCheck.cs` is unchanged. Its hint for an endpoint with no line still suggests a `resource` line without `access=`; pasting it fails the parse with the FR-260 message, which names the line and lists the five values. That makes the author choose the required access instead of copying a guess. Two tests beyond the plan cover the parser: `Parse_EachAccessValue_IsRead` and `Parse_AccessTwice_FailsNamingLine`. |
| 2026-11-30 | T3 | `tests/Harmony.Infrastructure.IntegrationTests/Harness/TestData.cs` changes too. `BoardMemberAsync` gains an optional role, defaulting to Member as before, and `RetrospectiveBoardAsync` builds a retrospective board as `CreateRetrospectiveCommandHandler` does. The FR-209 and access-facts tests need them. `BoardService.cs` also loses two trailing spaces (lines 556-557), so that the changed file passes the format check. |
| 2026-11-30 | T4 | `BaseBoardCommand.cs` is unchanged. Its helper that writes `BoardId` lands in T6 with its first user, so it is not added untested. |
| 2026-11-30 | T4 | `AccessDecision` is a record with `Outcome` (`AccessOutcome`: Allowed, Hidden or Forbidden), `Kind`, `ResourceId`, `OwningBoardId` and `CallerLevel`. `IResourceAuthorizer` has one method, `AuthorizeAsync(request, userId)`. The behaviour records the request type, required access and decision in `ResourceAuthorizationContext` for NFR-206. Several primaries, a workspace primary with board items, and a required access that does not fit the primary kind throw `InvalidOperationException`: these are declaration errors, not refusals. |
| 2026-11-30 | T4 | `ResourceAccessService.cs` (T3) returns `Task<BoardAccessFacts?>` and `Task<WorkspaceAccessFacts?>`, which removes three nullable warnings that T3 had added. `CurrentUserService.cs` also loses three trailing spaces (lines 13, 16, 40), so that the changed file passes the format check. |
| 2026-11-30 | T4 | The guard lives in `RequestDeclarationTests.cs` as `IdDeclarationGuard`, with self-tests on fixture requests in the test assembly, because the real scan has nothing to check until T5. `ExemptIds` also has `Everywhere` names (`UserId`, `UpdateId`), as the per-request table says. `ExemptIds_EachEntryNamesAnIdMemberOfItsRequest` keeps the entries from going stale. |
| 2026-11-30 | T4 | `InternalCallTests` sends the trusted-client header, as Automations does: `AddUserCardCommandHandler` refuses a call with neither a login nor that header. T9 replaces that check with `IsInternalCall`. |
| 2026-11-30 | T5 | `AddUserBoardCommand` is declared in T5, not T6 (board-admin, primary board `BoardId`), and its line `POST api/Board/{id}/members` is flipped in T5, so the baseline goes 80 → 68, not 69. Its handler sends the newly declared `AddWorkspaceMemberCommand` from an outer request that was not yet declared, so the step checked the nested send and refused it. That turned the known-gap row into a refusal before its line was flipped. The nested send runs before the board membership is stored, so nothing was written. T6 still copies its route ID and declares the other 30 types, and its baseline step is 68 → 38. |
| 2026-11-30 | T5 | `HarmonyApiFactory` registers `CapturedLogs` as an `ILoggerProvider`: Serilog runs with `writeToProviders: true`, so entries reach it. `HiddenAndForbiddenTests.cs` also holds `ResponseBodies`, the NFR-205 body assertions that later tasks reuse. `GetWorkspaceUsersQuery.cs` loses one trailing space so that it passes the format check. |
| 2026-11-30 | T6 | `LoadCardQuery` (read, primary card) and `CreateChildIssueCommand` (change, primary card, same-board list, owning board written) are declared in T6, not T7, and their lines `GET api/Cards/{id}` and `POST api/Cards/{id}/childissue` are flipped. This is the same reason as for `AddUserBoardCommand` in T5: both send `GetIssueTypesQuery` (and `LoadCard` also `GetBoardListsQuery`), which T6 declares, so their non-member rows were refused before their lines were flipped. T6 flips 32 lines (baseline 68 → 36), and T7 then flips the remaining 34 (36 → 2). |
| 2026-11-30 | T6 | `GetWorkItemsQuery.IssueTypes`, `BoardLists` and `Sprints` need no `ExemptIds` entry: their names do not end in `Ids` or `Cards`, so the guard does not treat them as ID members. The five planned entries for `GetBoardQuery` and `LoadBoardListQuery` are there. `FixtureOptions` has only `RetrospectiveBoard` so far; the visibility and membership options come with their first users (T9, T10). One test beyond the plan: `OwningBoardTests.StartSprint_SprintOfInvisibleBoard_BodyBoardIsCallers_Returns404`. |
| 2026-11-30 | T6 | `AccessRefusalFilter` also takes `ResourceAuthorizationContext` and `ICurrentUserService` to log handler refusals. Six changed files lose old whitespace issues (`if(` spacing, trailing spaces) so that they pass the format check: `GetBacklogQuery.cs`, `GetWorkItemsQuery.cs`, `GetBoardHandler.cs`, `MoveToSprintCommand.cs`, `LoadBoardListHandler.cs` and `CreateOrEditWorkspaceCommandHandler.cs`. |
| 2026-11-30 | T7 | T7 declares 34 types and flips 34 lines (baseline 36 → 2), because `LoadCardQuery` and `CreateChildIssueCommand` moved to T6. The "issue type, sprint or label from another board" rows are one theory, `OwningBoardTests.CardRequest_ItemOfOtherBoard_Returns404`. Nine changed request files lose old tab and spacing issues so that they pass the format check. |
| 2026-11-30 | T7 | **Defect found, outside #27:** `InMemoryCacheService.HashMGetFields` throws `NullReferenceException` when a board has no cached card summaries, so `POST api/Cards/{id}/links` stores the link and then answers 500 (`CreateLinkCommandHandler` → `CardSummaryService.UpdateCardSummaries`). Loading the board does not fill that cache. The matrix counts a 500 as "let in", so no test had shown it. `CreateLink_TargetOnObservedBoard_Links` asserts what FR-208 requires: not refused (not 403 or 404) and the link stored. The defect needs its own bug issue (Track S): filed as #29; it is not fixed here. |
| 2026-11-30 | T8 | `UndeclaredRequests` lists 15 types. Ten are `self`: `GetUserBoardsQuery`, `GetUserWorkspacesQuery`, `GlobalSearchQuery`, `InitAdvancedSearchQuery`, `GetUserQuery`, `UpdatePasswordCommand`, `UpdateProfileCommand`, `UploadProfilePictureCommand`, `GetUserNotificationsQuery` and `UpdateUserNotificationsCommand`. Five are `internal`: the five automation requests, which `Harmony.Automations` serves without the step (authenticating that service is R-10). No request type is `public` or `administration`: those endpoints do not use MediatR requests. As the plan text says, `ListedInternalOrSelf_NotSentAsResourceByControllers` checks that no `Harmony.Api` controller names an `internal` type. `EveryRequestType_DeclaresAccessOrIsListed` also fails on stale entries. |
| 2026-11-30 | T8 | `SearchCardsHandler` gains `IBoardService` and `ICurrentUserService`, and `GetWorkspaceBoardsHandler` gains `IBoardService`, to read the visible boards. `DatabaseSearchService` treats a null board list as empty. The `GET api/Workspace/{id}` guard is a second row of the `WorkspaceBoards_Insider_ReturnsWorkspaceAndPublicNotPrivate` theory. `ICardService.cs` and `DatabaseSearchService.cs` lose old whitespace issues so that they pass the format check. |
| 2026-11-30 | T9 | **Red tests that started green.** `BoardMemberMatrixTests` (46 rows) and `WorkspaceMemberMatrixTests` (11 rows) passed on their first run, because the T5 and T6 declarations already enforce `board-admin` and `workspace-creator`. So did six handler tests whose behaviour already worked: `SetStatus_MemberPromotesSelf_*`, `AddMember_AdminAddsWorkspaceMember_*`, `SecondAdmin_*`, `AddCardMember_MemberAddsObserver_*`, `AddCardMember_AdminAddsWorkspaceMember_*` and `Creator_AddRemoveRenameStatusEdit_*`. The other 10 handler tests failed first, for the expected reasons. To prove the comparison can fail, `FixtureSnapshotTests` (new, FR-214) changes a card, a checklist item, a board member, a workspace member and a caller's workspace and expects each snapshot to differ. |
| 2026-11-30 | T9 | **Additions to the plan.** `RemoveMember_OnlyAdminOfTwoBoards_MessageSaysTwoBoards` covers FR-234's plural message, and `RemoveMemberWithBoardMemberships_NotAMember_ReturnsNullAndKeepsBoardMemberships` covers the "not a member" case. `RemoveMemberWithBoardMembershipsAsync` returns null when the user is not a workspace member; the interface declares `Task<IReadOnlyList<Guid>>` without `?`, because Harmony.Application has nullable annotations disabled and `?` would add a CS8632 warning. The handler messages are constants on `AccessMessages`. `AddUserBoardCommandHandler` drops `IUserWorkspaceRepository` and `ISender` and gains `IResourceAccessService`: "workspace member" means a `UserWorkspaces` row or the workspace creator, as in `AccessLevels`. `AddUserCardCommandHandler` gains `IResourceAccessService` and reads the board from `IBoardService.GetBoardInfo` for the email URL. For a retrospective board, it decides both users' levels on the parent board, as the step does. |
| 2026-11-30 | T9 | **Harness changes.** `RoleRuleRunner` uses the same options for the owner's fixture, with the owner as comment author. The `POST api/Files` file-count check moves to T10, the first rule where that line is forbidden: in T9 it is a `change` line, which the Board Member rule lets in. `Rule` gains the five role values, and the new `RoleExpectation` enum and `RowVerdict.Expect` derive each rule's rows from `access=`. `UserBoardRepository.cs` and `UserWorkspaceRepository.cs` lose old whitespace issues so that they pass the format check (whitespace only, checked with `git diff -w`). |
| 2026-11-30 | T10 | **Red tests that started green.** `ObserverMatrixTests`, `PublicReaderMatrixTests` and `WorkspaceInsiderMatrixTests` (207 rows) passed on their first run, because the T5 to T8 declarations already refuse `change` and `board-admin` for Observers and public readers. The step refusals behind the FR-227 author cases also passed first: `ObserverEditsOwnComment_Returns403` and `RemovedFromPrivateBoard_EditsOwnComment_Returns404`. So did `WorkspaceBoard_ExplicitObserverRole_*`, `PublicBoardInOwnWorkspace_*`, `Retrospective_ObserverOnParent_CreateCard_Returns403` and the six `RoleRead_*` rows. `AdminEditsOrDeletesOthersComment_Returns403Unchanged` failed first, with 200 instead of 403. The handlers now return the forbidden body with `UnauthorisedAccess`. |
| 2026-11-30 | T10 | **The `POST api/Files` check uses a probe, not a file count.** The matrix body sends no `Data`, so a refused upload could write nothing anyway, and a count of the `Files` folder would race with the rule classes running in parallel. Instead, `RoleRuleRunner` gives the refused request and the owner's request each some bytes and a file name with an extension no other request uses. No file may carry the refused request's extension, and a file must carry the owner's, which proves the check can fail. |
| 2026-11-30 | T10 | **Placement and setup.** `RoleRead_LoadAndGetCard_BodyEqualsBoardMembers` lives in a new `Membership/RoleReadTests.cs`, with new users per row. The bodies are compared whole; no user-specific field had to be removed. Its `load` body sends empty `ListIds`, `IssueTypeIds` and `Assignees`, as the client does: `BoardService.LoadBoard` reads `ListIds.Count` without a null check (existing, not changed). `Retrospective_ObserverOnParent_CreateCard_Returns403` gives the retrospective board a list and an issue type, so that only the access level can refuse. `UpdateCommentCommandHandler.cs` loses two old `if(` whitespace issues (whitespace only). **NFR-204, local measurement:** the full Api test command takes 28 s locally for 748 tests, under the 5-minute trigger, so `read` rows keep a fixture each; the CI time is recorded in T14. |
| 2026-11-30 | T11 | `MembersLists_AfterAddAndRoleChange_ShowBothOnNextRead` failed first, on the cached `GET api/Board/{id}/members` list. `GET api/Cards/{id}/members` is not cached (`GetCardMembersHandler` reads the board members from the database), so the test asserts it as a guard; its body has no role, so it is checked for the added user only. The four guards passed first, as planned. Each of the five handlers gains `ICacheService` and clears `CacheKeys.BoardMembers` after its save succeeds. `AddUserCardCommandHandler` clears it only when it adds the user to the board, and `RemoveWorkspaceMemberCommandHandler` clears it for each board the cascade touched. `CacheKeys.BoardAssignees` (the 5-minute list `load` uses to show card members) is not cleared; the plan names only the member list, and its behaviour is unchanged from before this feature. |
| 2026-11-30 | T12 | The three cases passed on their first run, so no resolution query had to be merged. Measured: `GetBoardQuery` 2 commands (budget 3), `UpdateListItemCheckedCommand` 3 (budget 4), `MoveToSprintCommand` with two cards 5 (budget 6). Each test also asserts that the check sent at least one command, so the counter cannot pass while seeing nothing, and that the owner is allowed. `CommandCounter` records command texts, not just a number, so a failure lists the commands sent. It is exposed as `ApiTestHost.Commands`. `ProviderSetupParityTests` still passes (3/3). |
| 2026-11-30 | T13 | **Client (FR-250, FR-251).** These are verification-only (spec, Flagged concern 13), so no test came first. Their proof is that the client compiles, plus the T14 smoke run; a clean rebuild of `Harmony.Client` reports the same 301 distinct warnings with and without the change. `ResultExtensions` reads a 2xx response as before. A non-2xx response that is empty or has no `succeeded` property becomes a failed result with "The request could not be completed. Please try again.", for `ToResult<T>`, `ToResult` and `ToPaginatedResult<T>` alike. `Board.razor.cs` shows the lock view for `UnauthorisedAccess` and `NotFound` and reads the first message only if there is one. It loses two old whitespace issues (`if(` spacing; a stray `;` after a `}` moves to its own line), whitespace only. |
| 2026-11-30 | T13 | **Docs.** The ADR already existed with `status: accepted` (written at spec time, concern 3), so it is unchanged. The roadmap's new items (concerns 6, 7, 8 and 12) go under "Later (not in the 30)", where the roadmap keeps unnumbered items. The overview also records concerns 6, 7 and 8 as Known issues, next to the authorization rules. `AGENTS.md` also says a new `resource` line needs its `access=`. The matrix legend gains a "Role rules" entry, and its Non-member entry says R-08 closed the last gap. Spec #22 NFR-001 gets the dated note with the measured local time. **harmony-docs:** branch `feature/27-board-roles`, [PR chsakell/harmony-docs#1](https://github.com/chsakell/harmony-docs/pull/1), linked to #27 and #28, with "do not merge until the release ships" (concern 10). |
| 2026-11-30 | T14 | **NFR-201 had no tagged test.** Verification found that the tests the Coverage table names for NFR-201 did not carry its tag. `NonMemberMatrixTests.NonMemberRequest_ResourceEndpoint_Returns403Or404`, the five role-rule theories and `RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed` gain `[Trait("Requirement", "NFR-201")]`. Only the tag changes; the NFR-201 filter now runs 1 unit test and 344 Api rows (80 non-member, 264 role). |
| 2026-11-30 | T14 | **Results.** The FR-260 local check failed the matrix both ways (`access=` removed, then `access=write` on line 34), and each message names the line. The smoke run passed: startup and health were checked in the session, and chsakell checked the browser flows. NFR-204: the CI `Api integration tests` step took 36 s on `ubuntu-latest` (run 46509157168). Code warnings are 578, below the baseline of 585. |
| 2026-11-30 | T14 | **Review fix (NFR-206).** The pre-PR review found that a string ID that does not parse (`CreateBoardCommand.WorkspaceId`) reached the refusal log as caller-supplied text. `ResourceAuthorizer` now records `<invalid>` for such an ID and the normalized GUID for one that parses, and `PrimaryDeclaration.RawId` is renamed `RecordedId`. The fix is tested by `ResourceAuthorizerTests.Authorize_UnparsableStringId_RecordsPlaceholderNotTheText` and `Authorize_StringIdThatParses_RecordsTheGuid`. The `AccessDecision` doc comment changes too. |
| 2026-11-30 | T14 | **Review findings outside the plan.** Two files that the Files table lists are unchanged. `RowRunner.cs` needed no change: the role-rule logic lives in the new `RoleRuleRunner`, which calls `RowRunner.SendAsync` unchanged. `AdvancedSearchCommandHandler.cs` needed none either: it already passes the board or the caller's boards, and `DatabaseSearchService` now applies them. Also filed, not fixed: #30, where a workspace member added to a retrospective card gets the `UserBoards` row on the retrospective board, which grants nothing, because FR-209 checks the parent board. The right behaviour is a product decision. |
