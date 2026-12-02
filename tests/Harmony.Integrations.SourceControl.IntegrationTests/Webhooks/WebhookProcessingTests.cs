using System.Net;
using Harmony.Application.Features.SourceControl.Commands.CreateBranch;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePullRequest;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePush;
using Harmony.Integrations.SourceControl.IntegrationTests.Harness;
using Shouldly;
using Xunit;
using static Harmony.Integrations.SourceControl.IntegrationTests.Harness.GitHubDeliveries;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Webhooks
{
    /// <summary>
    /// A signed delivery that fails is answered with a 5xx status, so the failure shows in GitHub's delivery log and
    /// can be redelivered, instead of 200 (#40).
    /// </summary>
    [Trait("Bug", "40")]
    public sealed class WebhookProcessingTests : IAsyncDisposable
    {
        private const string Secret = "test-webhook-secret";

        private readonly SourceControlFactory factory = SourceControlFactory.WithSecret(Secret);
        private readonly long repositoryId = NewRepositoryId();

        [Fact]
        public async Task Push_WhoseProcessingFails_IsAnsweredWith500()
        {
            factory.Mediator.OnSend = _ => throw new InvalidOperationException("MongoDB is not reachable.");

            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, "push", Push(repositoryId, "HAR-1-add-tests", "c0ffee01")), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }

        [Fact]
        public async Task PullRequest_WhoseProcessingFails_IsAnsweredWith500()
        {
            factory.Mediator.OnSend = _ => throw new InvalidOperationException("MongoDB is not reachable.");

            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, "pull_request", PullRequestOpened(repositoryId, "HAR-1-add-tests")), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }

        /// <summary>
        /// GitHub sends this push (<c>head_commit: null</c>) with every branch deletion. Once failures stop being
        /// answered with 200 it must not become a 500: the <c>delete</c> event removes the branch.
        /// </summary>
        [Fact]
        public async Task BranchDeletionPush_IsAccepted_AndNotProcessed()
        {
            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, "push", BranchDeletionPush(repositoryId, "HAR-1-add-tests")), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            factory.Mediator.Received.ShouldBeEmpty();
        }

        [Fact]
        public async Task SignedEvents_AreProcessed()
        {
            var client = factory.CreateHttpsClient();
            var cancellationToken = TestContext.Current.CancellationToken;

            var created = await client.SendAsync(Signed(Secret, "create", BranchCreated(repositoryId, "HAR-1-add-tests")), cancellationToken);
            var pushed = await client.SendAsync(Signed(Secret, "push", Push(repositoryId, "HAR-1-add-tests", "c0ffee01")), cancellationToken);
            var opened = await client.SendAsync(Signed(Secret, "pull_request", PullRequestOpened(repositoryId, "HAR-1-add-tests")), cancellationToken);

            created.StatusCode.ShouldBe(HttpStatusCode.OK);
            pushed.StatusCode.ShouldBe(HttpStatusCode.OK);
            opened.StatusCode.ShouldBe(HttpStatusCode.OK);
            factory.Mediator.Received.Select(command => command.GetType()).ShouldBe(
                [typeof(CreateBranchCommand), typeof(CreatePushCommand), typeof(CreatePullRequestCommand)]);
        }

        public ValueTask DisposeAsync() => factory.DisposeAsync();
    }
}
