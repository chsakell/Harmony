using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Domain.Enums;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// The authorizer resolves a request's declared IDs through <see cref="IResourceAccessService"/> and decides
    /// allowed, hidden or forbidden (plan #27, T4).
    /// </summary>
    public class ResourceAuthorizerTests
    {
        private const string UserId = "caller";

        private readonly IResourceAccessService _access = Substitute.For<IResourceAccessService>();
        private readonly ResourceAuthorizer _authorizer;

        private readonly Guid _workspaceId = Guid.NewGuid();
        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _cardId = Guid.NewGuid();

        public ResourceAuthorizerTests()
        {
            _authorizer = new ResourceAuthorizer(_access);
        }

        public static TheoryData<RequiredAccess, AccessLevel, AccessOutcome> BoardTable => new()
        {
            { RequiredAccess.Read, AccessLevel.None, AccessOutcome.Hidden },
            { RequiredAccess.Read, AccessLevel.PublicReader, AccessOutcome.Allowed },
            { RequiredAccess.Read, AccessLevel.Observer, AccessOutcome.Allowed },
            { RequiredAccess.Read, AccessLevel.Member, AccessOutcome.Allowed },
            { RequiredAccess.Read, AccessLevel.Admin, AccessOutcome.Allowed },
            { RequiredAccess.Change, AccessLevel.None, AccessOutcome.Hidden },
            { RequiredAccess.Change, AccessLevel.PublicReader, AccessOutcome.Forbidden },
            { RequiredAccess.Change, AccessLevel.Observer, AccessOutcome.Forbidden },
            { RequiredAccess.Change, AccessLevel.Member, AccessOutcome.Allowed },
            { RequiredAccess.Change, AccessLevel.Admin, AccessOutcome.Allowed },
            { RequiredAccess.BoardAdmin, AccessLevel.None, AccessOutcome.Hidden },
            { RequiredAccess.BoardAdmin, AccessLevel.PublicReader, AccessOutcome.Forbidden },
            { RequiredAccess.BoardAdmin, AccessLevel.Observer, AccessOutcome.Forbidden },
            { RequiredAccess.BoardAdmin, AccessLevel.Member, AccessOutcome.Forbidden },
            { RequiredAccess.BoardAdmin, AccessLevel.Admin, AccessOutcome.Allowed },
        };

        [Theory]
        [Trait("Requirement", "FR-202")]
        [Trait("Requirement", "FR-220")]
        [Trait("Requirement", "FR-221")]
        [Trait("Requirement", "FR-223")]
        [MemberData(nameof(BoardTable))]
        public async Task Authorize_RequiredAccessByLevel_AllowsHidesOrForbids(RequiredAccess required, AccessLevel level,
            AccessOutcome expected)
        {
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, level);

            var decision = await _authorizer.AuthorizeAsync(Request(required, d => d.Primary(ResourceKind.Card, _cardId)), UserId);

            decision.Outcome.ShouldBe(expected);
        }

        public static TheoryData<RequiredAccess, bool, bool, AccessOutcome> WorkspaceTable => new()
        {
            { RequiredAccess.WorkspaceMember, true, false, AccessOutcome.Allowed },
            { RequiredAccess.WorkspaceMember, false, true, AccessOutcome.Allowed },
            { RequiredAccess.WorkspaceMember, false, false, AccessOutcome.Hidden },
            { RequiredAccess.WorkspaceCreator, true, false, AccessOutcome.Allowed },
            { RequiredAccess.WorkspaceCreator, false, true, AccessOutcome.Forbidden },
            { RequiredAccess.WorkspaceCreator, false, false, AccessOutcome.Hidden },
        };

        [Theory]
        [Trait("Requirement", "FR-201")]
        [Trait("Requirement", "FR-230")]
        [MemberData(nameof(WorkspaceTable))]
        public async Task Authorize_WorkspaceAccess_AllowsHidesOrForbids(RequiredAccess required, bool isCreator, bool isMember,
            AccessOutcome expected)
        {
            _access.GetWorkspaceAccessAsync(_workspaceId, UserId).Returns(new WorkspaceAccessFacts(_workspaceId, isCreator, isMember));

            var decision = await _authorizer.AuthorizeAsync(
                Request(required, d => d.Primary(ResourceKind.Workspace, _workspaceId)), UserId);

            decision.Outcome.ShouldBe(expected);
        }

        [Theory]
        [Trait("Requirement", "FR-203")]
        [InlineData(ResourceKind.Board, RequiredAccess.Read)]
        [InlineData(ResourceKind.Card, RequiredAccess.Change)]
        [InlineData(ResourceKind.Workspace, RequiredAccess.WorkspaceMember)]
        public async Task Authorize_UnknownPrimary_IsHidden(ResourceKind kind, RequiredAccess required)
        {
            var unknown = Guid.NewGuid();

            var decision = await _authorizer.AuthorizeAsync(Request(required, d => d.Primary(kind, unknown)), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden);
            decision.Kind.ShouldBe(kind);
            decision.ResourceId.ShouldBe(unknown.ToString());
        }

        [Theory]
        [Trait("Requirement", "FR-203")]
        [InlineData("not-a-guid")]
        [InlineData("")]
        [InlineData(null)]
        public async Task Authorize_UnparsableStringId_IsHidden(string? id)
        {
            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceMember, d => d.Primary(ResourceKind.Workspace, id)), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden);
            await _access.DidNotReceiveWithAnyArgs().GetWorkspaceAccessAsync(default, default);
        }

        [Theory]
        [Trait("Requirement", "NFR-206")]
        [InlineData("not-a-guid")]
        [InlineData("someone@example.com\nAccess allowed: forged entry")]
        [InlineData("")]
        [InlineData(null)]
        public async Task Authorize_UnparsableStringId_RecordsPlaceholderNotTheText(string? id)
        {
            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceMember, d => d.Primary(ResourceKind.Workspace, id)), UserId);

            decision.ResourceId.ShouldBe("<invalid>");
        }

        [Fact]
        [Trait("Requirement", "NFR-206")]
        public async Task Authorize_StringIdThatParses_RecordsTheGuid()
        {
            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceMember, d => d.Primary(ResourceKind.Workspace, $" {_workspaceId:B} ")), UserId);

            decision.ResourceId.ShouldBe(_workspaceId.ToString());
        }

        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task Authorize_StringId_ResolvesLikeGuid()
        {
            _access.GetWorkspaceAccessAsync(_workspaceId, UserId).Returns(new WorkspaceAccessFacts(_workspaceId, false, true));

            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceMember, d => d.Primary(ResourceKind.Workspace, _workspaceId.ToString())), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Allowed);
        }

        [Theory]
        [Trait("Requirement", "FR-202")]
        [InlineData(null)]
        [InlineData("")]
        public async Task Authorize_NoUser_IsHidden(string? userId)
        {
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            _access.GetBoardAccessAsync(_boardId, Arg.Any<string>()).Returns(Facts(_boardId, AccessLevel.PublicReader));

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Read, d => d.Primary(ResourceKind.Card, _cardId)), userId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden);
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task Authorize_SameBoardItemOnOtherBoard_IsHidden()
        {
            var listId = Guid.NewGuid();
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Admin);
            OwnedByMany(ResourceKind.List, new() { [listId] = Guid.NewGuid() });

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Card, _cardId);
                d.SameBoard(ResourceKind.List, listId);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden);
            decision.Kind.ShouldBe(ResourceKind.List);
            decision.ResourceId.ShouldBe(listId.ToString());
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task Authorize_SameBoardItemsOnOwningBoard_Allows()
        {
            var cards = new[] { Guid.NewGuid(), Guid.NewGuid() };
            var listId = Guid.NewGuid();
            Board(_boardId, AccessLevel.Member);
            OwnedBy(ResourceKind.Board, _boardId, _boardId);
            OwnedByMany(ResourceKind.Card, new() { [cards[0]] = _boardId, [cards[1]] = _boardId });
            OwnedByMany(ResourceKind.List, new() { [listId] = _boardId });

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Board, _boardId);
                d.SameBoard(ResourceKind.Card, cards);
                d.SameBoard(ResourceKind.List, listId);
                d.SameBoard(ResourceKind.Sprint, (Guid?)null);
                d.SameBoard(ResourceKind.Label, (IEnumerable<Guid>?)null);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Allowed);
            await _access.DidNotReceive().GetOwningBoardsAsync(ResourceKind.Sprint, Arg.Any<IReadOnlyCollection<Guid>>());
            await _access.DidNotReceive().GetOwningBoardsAsync(ResourceKind.Label, Arg.Any<IReadOnlyCollection<Guid>>());
        }

        [Fact]
        [Trait("Requirement", "FR-203")]
        [Trait("Requirement", "FR-207")]
        public async Task Authorize_UnknownIdInList_IsHidden()
        {
            var known = Guid.NewGuid();
            var unknown = Guid.NewGuid();
            OwnedBy(ResourceKind.Board, _boardId, _boardId);
            Board(_boardId, AccessLevel.Admin);
            OwnedByMany(ResourceKind.Card, new() { [known] = _boardId });

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Board, _boardId);
                d.SameBoard(ResourceKind.Card, [known, unknown]);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden);
            decision.ResourceId.ShouldBe(unknown.ToString());
        }

        [Theory]
        [Trait("Requirement", "FR-208")]
        [InlineData(AccessLevel.Observer, AccessOutcome.Allowed)]
        [InlineData(AccessLevel.PublicReader, AccessOutcome.Allowed)]
        [InlineData(AccessLevel.None, AccessOutcome.Hidden)]
        public async Task Authorize_VisibleOnlyTarget_AllowedWhenTargetBoardIsVisible(AccessLevel targetLevel, AccessOutcome expected)
        {
            var targetCardId = Guid.NewGuid();
            var targetBoardId = Guid.NewGuid();
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Member);
            OwnedBy(ResourceKind.Card, targetCardId, targetBoardId);
            Board(targetBoardId, targetLevel);

            var decision = await _authorizer.AuthorizeAsync(LinkRequest(targetCardId), UserId);

            decision.Outcome.ShouldBe(expected);
        }

        [Fact]
        [Trait("Requirement", "FR-208")]
        public async Task Authorize_VisibleOnlyTarget_UnknownIsHiddenAndNullIsIgnored()
        {
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Member);

            (await _authorizer.AuthorizeAsync(LinkRequest(Guid.NewGuid()), UserId)).Outcome.ShouldBe(AccessOutcome.Hidden);
            (await _authorizer.AuthorizeAsync(LinkRequest(null), UserId)).Outcome.ShouldBe(AccessOutcome.Allowed);
        }

        [Fact]
        [Trait("Requirement", "FR-208")]
        public async Task Authorize_VisibleOnlyTarget_CallerWhoCannotChangeSourceIsForbidden()
        {
            var targetCardId = Guid.NewGuid();
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Observer);
            OwnedBy(ResourceKind.Card, targetCardId, _boardId);

            (await _authorizer.AuthorizeAsync(LinkRequest(targetCardId), UserId)).Outcome.ShouldBe(AccessOutcome.Forbidden);
        }

        [Theory]
        [Trait("Requirement", "FR-209")]
        [InlineData(AccessLevel.Observer, AccessOutcome.Forbidden)]
        [InlineData(AccessLevel.None, AccessOutcome.Hidden)]
        [InlineData(AccessLevel.Member, AccessOutcome.Allowed)]
        public async Task Authorize_RetrospectiveBoard_UsesParentLevelButWritesOwnBoard(AccessLevel parentLevel, AccessOutcome expected)
        {
            var parentId = Guid.NewGuid();
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Admin, parentBoardId: parentId);
            Board(parentId, parentLevel);
            Guid? written = null;

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Card, _cardId);
                d.WritesOwningBoardTo(id => written = id);
            }), UserId);

            decision.Outcome.ShouldBe(expected);
            written.ShouldBe(expected == AccessOutcome.Allowed ? _boardId : (Guid?)null);
        }

        [Fact]
        [Trait("Requirement", "FR-209")]
        public async Task Authorize_RetrospectiveBoard_SameBoardIsTheRetrospectiveBoard()
        {
            var parentId = Guid.NewGuid();
            var listId = Guid.NewGuid();
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.None, parentBoardId: parentId);
            Board(parentId, AccessLevel.Member);
            OwnedByMany(ResourceKind.List, new() { [listId] = parentId });

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Card, _cardId);
                d.SameBoard(ResourceKind.List, listId);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Hidden, "a list of the parent board is not on the retrospective board");
        }

        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task Authorize_Allowed_WritesOwningBoard()
        {
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Member);
            Guid? written = null;

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Card, _cardId);
                d.WritesOwningBoardTo(id => written = id);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Allowed);
            decision.OwningBoardId.ShouldBe(_boardId);
            decision.CallerLevel.ShouldBe(AccessLevel.Member);
            written.ShouldBe(_boardId);
        }

        [Fact]
        [Trait("Requirement", "FR-214")]
        public async Task Authorize_Refused_DoesNotWriteOwningBoard()
        {
            OwnedBy(ResourceKind.Card, _cardId, _boardId);
            Board(_boardId, AccessLevel.Observer);
            Guid? written = null;

            var decision = await _authorizer.AuthorizeAsync(Request(RequiredAccess.Change, d =>
            {
                d.Primary(ResourceKind.Card, _cardId);
                d.WritesOwningBoardTo(id => written = id);
            }), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Forbidden);
            written.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-213")]
        public async Task Authorize_OptionalPrimaryAbsent_Allows()
        {
            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceCreator, d => d.OptionalPrimary(ResourceKind.Workspace, null)), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Allowed);
            _access.ReceivedCalls().ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-213")]
        public async Task Authorize_OptionalPrimaryPresent_IsChecked()
        {
            _access.GetWorkspaceAccessAsync(_workspaceId, UserId).Returns(new WorkspaceAccessFacts(_workspaceId, false, true));

            var decision = await _authorizer.AuthorizeAsync(
                Request(RequiredAccess.WorkspaceCreator, d => d.OptionalPrimary(ResourceKind.Workspace, _workspaceId)), UserId);

            decision.Outcome.ShouldBe(AccessOutcome.Forbidden);
        }

        [Fact]
        [Trait("Requirement", "NFR-202")]
        public async Task Authorize_NoPrimaryDeclared_Throws()
        {
            await Should.ThrowAsync<InvalidOperationException>(() =>
                _authorizer.AuthorizeAsync(Request(RequiredAccess.Read, d => d.SameBoard(ResourceKind.List, Guid.NewGuid())), UserId));
        }

        [Theory]
        [Trait("Requirement", "NFR-202")]
        [InlineData(ResourceKind.Workspace, RequiredAccess.Read)]
        [InlineData(ResourceKind.Card, RequiredAccess.WorkspaceMember)]
        public async Task Authorize_AccessThatDoesNotFitTheKind_Throws(ResourceKind kind, RequiredAccess required)
        {
            var id = Guid.NewGuid();
            OwnedBy(kind, id, _boardId);
            Board(_boardId, AccessLevel.Admin);
            _access.GetWorkspaceAccessAsync(id, UserId).Returns(new WorkspaceAccessFacts(id, true, true));

            await Should.ThrowAsync<InvalidOperationException>(() =>
                _authorizer.AuthorizeAsync(Request(required, d => d.Primary(kind, id)), UserId));
        }

        private IResourceRequest LinkRequest(Guid? targetCardId) => Request(RequiredAccess.Change, d =>
        {
            d.Primary(ResourceKind.Card, _cardId);
            d.VisibleOnly(ResourceKind.Card, targetCardId);
        });

        private void OwnedBy(ResourceKind kind, Guid id, Guid boardId) =>
            _access.GetOwningBoardAsync(kind, id).Returns((Guid?)boardId);

        private void OwnedByMany(ResourceKind kind, Dictionary<Guid, Guid> owners) =>
            _access.GetOwningBoardsAsync(kind, Arg.Any<IReadOnlyCollection<Guid>>())
                .Returns(call => (IReadOnlyDictionary<Guid, Guid>)call.Arg<IReadOnlyCollection<Guid>>()
                    .Where(owners.ContainsKey)
                    .ToDictionary(id => id, id => owners[id]));

        private void Board(Guid boardId, AccessLevel level, Guid? parentBoardId = null) =>
            _access.GetBoardAccessAsync(boardId, UserId).Returns(Facts(boardId, level, parentBoardId));

        /// <summary>Stored facts that <see cref="AccessLevels.Decide"/> turns into <paramref name="level"/>.</summary>
        private BoardAccessFacts Facts(Guid boardId, AccessLevel level, Guid? parentBoardId = null) => level switch
        {
            AccessLevel.None => new(boardId, _workspaceId, BoardVisibility.Private, null, false, false, parentBoardId),
            AccessLevel.PublicReader => new(boardId, _workspaceId, BoardVisibility.Public, null, false, false, parentBoardId),
            AccessLevel.Observer => new(boardId, _workspaceId, BoardVisibility.Private, UserBoardAccess.Observer, true, false, parentBoardId),
            AccessLevel.Member => new(boardId, _workspaceId, BoardVisibility.Private, UserBoardAccess.Member, true, false, parentBoardId),
            _ => new(boardId, _workspaceId, BoardVisibility.Private, UserBoardAccess.Admin, true, false, parentBoardId),
        };

        private static IResourceRequest Request(RequiredAccess required, Action<IResourceDeclaration> declare) =>
            new TestRequest(required, declare);

        private sealed class TestRequest(RequiredAccess required, Action<IResourceDeclaration> declare) : IResourceRequest
        {
            RequiredAccess IResourceRequest.RequiredAccess => required;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => declare(declaration);
        }
    }
}
