using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Exceptions;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// The pipeline step (plan #27, T4): it checks declared requests before their handler runs, and skips internal
    /// calls and requests that a handler sends inside an authorized request.
    /// </summary>
    public class ResourceAuthorizationBehaviorTests
    {
        private const string UserId = "caller";
        private const string Handled = "handled";

        private readonly ICurrentUserService _currentUser = Substitute.For<ICurrentUserService>();
        private readonly IResourceAuthorizer _authorizer = Substitute.For<IResourceAuthorizer>();
        private readonly ResourceAuthorizationContext _context = new();
        private readonly IStringLocalizer<AccessMessages> _localizer = Substitute.For<IStringLocalizer<AccessMessages>>();

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _cardId = Guid.NewGuid();

        public ResourceAuthorizationBehaviorTests()
        {
            _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _currentUser.UserId.Returns(UserId);
        }

        [Fact]
        [Trait("Requirement", "NFR-202")]
        public async Task Handle_UndeclaredRequest_PassesThrough()
        {
            var result = await Behavior<UndeclaredRequest>().Handle(new UndeclaredRequest(), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken);

            result.ShouldBe(Handled);
            await _authorizer.DidNotReceiveWithAnyArgs().AuthorizeAsync(default!, default!);
        }

        [Fact]
        [Trait("Requirement", "FR-215")]
        public async Task Handle_InternalCall_SkipsCheck()
        {
            _currentUser.IsInternalCall.Returns(true);
            Decide(AccessDecision.Hidden(ResourceKind.Card, _cardId.ToString()));

            var result = await Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken);

            result.ShouldBe(Handled);
            await _authorizer.DidNotReceiveWithAnyArgs().AuthorizeAsync(default!, default!);
        }

        [Fact]
        [Trait("Requirement", "FR-216")]
        public async Task Handle_TrustedHeaderOnly_StillChecked()
        {
            _currentUser.IsTrustedClientRequest.Returns(true);
            _currentUser.IsInternalCall.Returns(false);
            Decide(AccessDecision.Hidden(ResourceKind.Card, _cardId.ToString()));
            var handlerCalled = false;

            await Should.ThrowAsync<AccessRefusedException>(async () => await Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), (_, _) =>
            {
                handlerCalled = true;
                return ValueTask.FromResult(Handled);
            }, TestContext.Current.CancellationToken));

            handlerCalled.ShouldBeFalse();
            await _authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), UserId);
        }

        [Theory]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-205")]
        [InlineData(AccessOutcome.Hidden, ResultCode.NotFound, "The requested item was not found.")]
        [InlineData(AccessOutcome.Forbidden, ResultCode.UnauthorisedAccess, "You are not authorized to access this resource.")]
        public async Task Handle_Refused_ThrowsAndHandlerNotCalled(AccessOutcome outcome, ResultCode code, string message)
        {
            Decide(outcome == AccessOutcome.Hidden
                ? AccessDecision.Hidden(ResourceKind.Card, _cardId.ToString())
                : AccessDecision.Forbidden(ResourceKind.Card, _cardId.ToString(), _boardId));
            var handlerCalled = false;

            var exception = await Should.ThrowAsync<AccessRefusedException>(async () => await Behavior<DeclaredRequest>().Handle(
                new DeclaredRequest(_cardId), (_, _) =>
                {
                    handlerCalled = true;
                    return ValueTask.FromResult(Handled);
                }, TestContext.Current.CancellationToken));

            handlerCalled.ShouldBeFalse();
            exception.Code.ShouldBe(code);
            exception.Message.ShouldBe(message);
            exception.UserId.ShouldBe(UserId);
            exception.RequestType.ShouldBe(nameof(DeclaredRequest));
            exception.Kind.ShouldBe(ResourceKind.Card);
            exception.ResourceId.ShouldBe(_cardId.ToString());
            exception.RequiredAccess.ShouldBe(RequiredAccess.Change);
        }

        [Fact]
        [Trait("Requirement", "FR-215")]
        public async Task Handle_NestedRequest_SkipsCheck()
        {
            Decide(AccessDecision.Allowed(ResourceKind.Card, _cardId.ToString(), _boardId));
            var inner = Behavior<DeclaredRequest>();

            await Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), async (_, _) =>
            {
                _context.IsInsideAuthorizedRequest.ShouldBeTrue();
                return await inner.Handle(new DeclaredRequest(Guid.NewGuid()), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken);
            }, TestContext.Current.CancellationToken);

            await _authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), UserId);
            _context.IsInsideAuthorizedRequest.ShouldBeFalse("the flag lasts only for the outer request");

            await Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken);
            await _authorizer.Received(2).AuthorizeAsync(Arg.Any<IResourceRequest>(), UserId);
        }

        [Fact]
        [Trait("Requirement", "NFR-202")]
        public async Task Handle_UndeclaredOuterRequest_StillChecksNestedRequest()
        {
            Decide(AccessDecision.Hidden(ResourceKind.Card, _cardId.ToString()));

            await Should.ThrowAsync<AccessRefusedException>(async () => await Behavior<UndeclaredRequest>().Handle(new UndeclaredRequest(),
                (_, _) => Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken),
                TestContext.Current.CancellationToken));
        }

        [Fact]
        [Trait("Requirement", "FR-214")]
        public async Task Handle_HandlerThrows_ClearsNestedFlag()
        {
            Decide(AccessDecision.Allowed(ResourceKind.Card, _cardId.ToString(), _boardId));

            await Should.ThrowAsync<InvalidOperationException>(async () => await Behavior<DeclaredRequest>().Handle(
                new DeclaredRequest(_cardId), (_, _) => throw new InvalidOperationException("handler failed"), TestContext.Current.CancellationToken));

            _context.IsInsideAuthorizedRequest.ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "NFR-206")]
        public async Task Handle_Checked_RecordsRequestInContext()
        {
            Decide(AccessDecision.Allowed(ResourceKind.Card, _cardId.ToString(), _boardId));

            await Behavior<DeclaredRequest>().Handle(new DeclaredRequest(_cardId), (_, _) => ValueTask.FromResult(Handled), TestContext.Current.CancellationToken);

            _context.RequestType.ShouldBe(nameof(DeclaredRequest));
            _context.RequiredAccess.ShouldBe(RequiredAccess.Change);
            _context.Decision.ShouldNotBeNull().OwningBoardId.ShouldBe(_boardId);
        }

        private void Decide(AccessDecision decision) =>
            _authorizer.AuthorizeAsync(Arg.Any<IResourceRequest>(), Arg.Any<string>()).Returns(decision);

        private ResourceAuthorizationBehavior<TRequest, string> Behavior<TRequest>()
            where TRequest : IRequest<string> =>
            new(_currentUser, _authorizer, _context, _localizer);

        public sealed class UndeclaredRequest : IRequest<string>;

        public sealed class DeclaredRequest(Guid cardId) : IRequest<string>, IResourceRequest
        {
            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, cardId);
        }
    }
}
