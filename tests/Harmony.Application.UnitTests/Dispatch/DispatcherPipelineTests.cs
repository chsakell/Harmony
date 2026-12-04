using Harmony.Application.Authorization;
using Harmony.Application.Exceptions;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>
    /// The dispatcher with the Api's settings and the real authorization step (spec #46, FR-421 to FR-430), on probe
    /// requests whose handler records what it was given.
    /// </summary>
    public sealed class DispatcherPipelineTests : IDisposable
    {
        private const string UserId = "caller";

        private readonly ProbeDispatcher dispatcher = new();
        private readonly Guid boardId = Guid.NewGuid();
        private readonly Guid cardId = Guid.NewGuid();

        public void Dispose() => dispatcher.Dispose();

        [Fact]
        [Trait("Requirement", "FR-421")]
        public async Task Send_Once_RunsHandlerOnce()
        {
            Allow();

            await SendAsync(new DeclaredProbe("outer", cardId));

            dispatcher.Log.Runs.ShouldHaveSingleItem().Request.ShouldBe("outer");
        }

        [Fact]
        [Trait("Requirement", "FR-422")]
        public async Task Send_HandlerReturnsObject_SenderGetsSameInstance()
        {
            Allow();
            var expected = new ProbeResult();

            var result = await SendAsync(new DeclaredProbe("outer", cardId) { Result = expected });

            result.ShouldBeSameAs(expected);
        }

        [Fact]
        [Trait("Requirement", "FR-424")]
        public async Task Send_DeclaredAllowed_AuthorizesBeforeHandler()
        {
            Allow();

            await SendAsync(new DeclaredProbe("outer", cardId));

            dispatcher.Log.Events.ShouldBe(["authorize:outer", "handle:outer"]);
            await dispatcher.Authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), UserId);
        }

        [Fact]
        [Trait("Requirement", "FR-425")]
        public async Task Send_Refused_HandlerNotRun()
        {
            dispatcher.Decide(AccessDecision.Hidden(ResourceKind.Card, cardId.ToString()));

            await Should.ThrowAsync<AccessRefusedException>(() => SendAsync(new DeclaredProbe("outer", cardId)));

            dispatcher.Log.Runs.ShouldBeEmpty();
            dispatcher.Log.Events.ShouldBe(["authorize:outer"]);
        }

        [Fact]
        [Trait("Requirement", "FR-426")]
        public async Task Send_Refused_SenderGetsAccessRefusedExceptionWithSameFields()
        {
            dispatcher.Decide(AccessDecision.Forbidden(ResourceKind.Card, cardId.ToString(), boardId));

            var exception = await Should.ThrowAsync<AccessRefusedException>(() => SendAsync(new DeclaredProbe("outer", cardId)));

            exception.ShouldSatisfyAllConditions(
                () => exception.GetType().ShouldBe(typeof(AccessRefusedException)),
                () => exception.Code.ShouldBe(ResultCode.UnauthorisedAccess),
                () => exception.Message.ShouldBe(AccessMessages.Forbidden),
                () => exception.UserId.ShouldBe(UserId),
                () => exception.RequestType.ShouldBe(nameof(DeclaredProbe)),
                () => exception.Kind.ShouldBe(ResourceKind.Card),
                () => exception.ResourceId.ShouldBe(cardId.ToString()),
                () => exception.RequiredAccess.ShouldBe(RequiredAccess.Change));
        }

        [Fact]
        [Trait("Requirement", "FR-427")]
        public async Task Send_HandlerSendsInnerDeclaredRequest_InnerRunsDecisionRequestedOnce()
        {
            Allow();

            await SendAsync(new DeclaredProbe("outer", cardId) { Inner = new DeclaredProbe("inner", Guid.NewGuid()) });

            dispatcher.Log.Events.ShouldBe(["authorize:outer", "handle:outer", "handle:inner"]);
            await dispatcher.Authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), Arg.Any<string>());
        }

        [Fact]
        [Trait("Requirement", "FR-428")]
        public async Task Send_TwoScopes_EachHandlerAndStepGetsOwnScopedServices()
        {
            Allow();
            using var alice = dispatcher.BeginScope("alice");
            using var bob = dispatcher.BeginScope("bob");

            await alice.ServiceProvider.GetRequiredService<ISender>().Send(new DeclaredProbe("alice", cardId), TestContext.Current.CancellationToken);
            await bob.ServiceProvider.GetRequiredService<ISender>().Send(new DeclaredProbe("bob", cardId), TestContext.Current.CancellationToken);

            var runs = dispatcher.Log.Runs;
            runs.Select(run => (run.Request, run.UserId)).ShouldBe([("alice", "alice"), ("bob", "bob")]);
            runs[0].Scoped.ShouldBeSameAs(alice.ServiceProvider.GetRequiredService<ProbeScopedService>());
            runs[1].Scoped.ShouldBeSameAs(bob.ServiceProvider.GetRequiredService<ProbeScopedService>());
            runs[0].Scoped.ShouldNotBeSameAs(runs[1].Scoped);

            // The step asked with its own scope's user and recorded the check in its own scope's context.
            await dispatcher.Authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), "alice");
            await dispatcher.Authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), "bob");
            var aliceContext = alice.ServiceProvider.GetRequiredService<ResourceAuthorizationContext>();
            var bobContext = bob.ServiceProvider.GetRequiredService<ResourceAuthorizationContext>();
            aliceContext.ShouldNotBeSameAs(bobContext);
            aliceContext.RequestType.ShouldBe(nameof(DeclaredProbe));
            bobContext.RequestType.ShouldBe(nameof(DeclaredProbe));
        }

        [Fact]
        [Trait("Requirement", "FR-429")]
        public async Task Send_HandlerThrows_SenderGetsSameExceptionInstance()
        {
            Allow();
            var thrown = new InvalidOperationException("handler failed");

            var caught = await Should.ThrowAsync<InvalidOperationException>(() => SendAsync(new DeclaredProbe("outer", cardId) { Throws = thrown }));

            caught.ShouldBeSameAs(thrown);
        }

        /// <summary>
        /// The step has no token of its own to pass on, so the handler receiving the sender's token shows that the
        /// step was given it and passed it on.
        /// </summary>
        [Fact]
        [Trait("Requirement", "FR-430")]
        public async Task Send_WithToken_StepAndHandlerGetSameToken()
        {
            Allow();
            using var source = new CancellationTokenSource();

            await SendAsync(new DeclaredProbe("outer", cardId), source.Token);

            dispatcher.Log.Runs.ShouldHaveSingleItem().Token.ShouldBe(source.Token);
            await dispatcher.Authorizer.Received(1).AuthorizeAsync(Arg.Any<IResourceRequest>(), UserId);
        }

        [Fact]
        [Trait("Requirement", "FR-430")]
        public async Task Send_CancelledToken_DispatcherDoesNotThrowHandlerSeesCancelled()
        {
            Allow();
            using var source = new CancellationTokenSource();
            await source.CancelAsync();

            await Should.NotThrowAsync(() => SendAsync(new DeclaredProbe("outer", cardId), source.Token));

            dispatcher.Log.Runs.ShouldHaveSingleItem().Token.IsCancellationRequested.ShouldBeTrue();
        }

        private void Allow() => dispatcher.Decide(AccessDecision.Allowed(ResourceKind.Card, cardId.ToString(), boardId));

        /// <summary>Sends <paramref name="request"/> in a new request scope of <see cref="UserId"/>.</summary>
        private async Task<ProbeResult> SendAsync(DeclaredProbe request, CancellationToken? cancellationToken = null)
        {
            using var scope = dispatcher.BeginScope(UserId);
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            return await sender.Send(request, cancellationToken ?? TestContext.Current.CancellationToken);
        }
    }
}
