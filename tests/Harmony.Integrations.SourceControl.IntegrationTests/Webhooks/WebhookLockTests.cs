using System.Net;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePush;
using Harmony.Integrations.SourceControl.IntegrationTests.Harness;
using Mediator;
using Shouldly;
using Xunit;
using static Harmony.Integrations.SourceControl.IntegrationTests.Harness.GitHubDeliveries;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Webhooks
{
    /// <summary>
    /// Deliveries for the same repository are processed one at a time (#40). The handlers check, then insert
    /// (GetOrCreateRepository, CreateBranch) and MongoDB has no unique index to stop a duplicate, so two at once can
    /// store the same repository or branch twice.
    /// <para>
    /// Each test holds a first push inside the handler, then sends a second one. With a short lock timeout the second
    /// either runs while the first is held (the defect) or gives up waiting and is answered 503 (correct): both are
    /// events the test can wait for, so it needs no delays.
    /// </para>
    /// </summary>
    [Trait("Bug", "40")]
    public sealed class WebhookLockTests : IAsyncDisposable
    {
        private const string Secret = "test-webhook-secret";
        private static readonly TimeSpan LockTimeout = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        private readonly SourceControlFactory factory = SourceControlFactory.WithSecret(Secret, LockTimeout);
        private readonly long repositoryId = NewRepositoryId();
        private readonly TaskCompletionSource firstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource secondEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public WebhookLockTests()
        {
            factory.Mediator.OnSend = async command =>
            {
                switch (HeadCommitId(command))
                {
                    case "first":
                        firstEntered.TrySetResult();
                        await releaseFirst.Task;
                        break;
                    case "second":
                        secondEntered.TrySetResult();
                        break;
                }
            };
        }

        public static TheoryData<string, string> SameRepositoryBranches => new()
        {
            // Same card key: the old lock key.
            { "HAR-1-add-tests", "HAR-1-add-tests" },
            // No card key in the branch name.
            { "main", "main" },
            // Different branches of one repository both create the repository document if it is missing.
            { "HAR-1-add-tests", "HAR-2-fix-login" },
        };

        [Theory]
        [MemberData(nameof(SameRepositoryBranches))]
        public async Task SecondPush_ForARepositoryBeingProcessed_DoesNotRunAtTheSameTime(string firstBranch, string secondBranch)
        {
            var client = factory.CreateHttpsClient();
            var cancellationToken = TestContext.Current.CancellationToken;

            var first = client.SendAsync(Signed(Secret, "push", Push(repositoryId, firstBranch, "first")), cancellationToken);
            await firstEntered.Task.WaitAsync(Patience, cancellationToken);

            var second = client.SendAsync(Signed(Secret, "push", Push(repositoryId, secondBranch, "second")), cancellationToken);
            await Task.WhenAny(second, secondEntered.Task).WaitAsync(Patience, cancellationToken);

            secondEntered.Task.IsCompleted.ShouldBeFalse("the second push ran while the first was still being processed");
            (await second).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

            releaseFirst.TrySetResult();
            (await first).StatusCode.ShouldBe(HttpStatusCode.OK);

            // The lock is free again once the first push is done.
            var third = await client.SendAsync(Signed(Secret, "push", Push(repositoryId, secondBranch, "third")), cancellationToken);
            third.StatusCode.ShouldBe(HttpStatusCode.OK);
            factory.Mediator.Received.Select(HeadCommitId).ShouldBe(["first", "third"]);
        }

        [Fact]
        public async Task Push_ForAnotherRepository_IsNotBlocked()
        {
            var client = factory.CreateHttpsClient();
            var cancellationToken = TestContext.Current.CancellationToken;

            var first = client.SendAsync(Signed(Secret, "push", Push(repositoryId, "main", "first")), cancellationToken);
            await firstEntered.Task.WaitAsync(Patience, cancellationToken);

            var second = await client.SendAsync(Signed(Secret, "push", Push(NewRepositoryId(), "main", "second")), cancellationToken);

            second.StatusCode.ShouldBe(HttpStatusCode.OK);
            secondEntered.Task.IsCompleted.ShouldBeTrue();

            releaseFirst.TrySetResult();
            (await first).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        public async ValueTask DisposeAsync()
        {
            releaseFirst.TrySetResult();
            await factory.DisposeAsync();
        }

        private static string? HeadCommitId(IBaseRequest command) => (command as CreatePushCommand)?.HeadCommit?.Id;
    }
}
