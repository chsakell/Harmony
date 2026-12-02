using System.Net;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePush;
using Harmony.Integrations.SourceControl.IntegrationTests.Harness;
using Shouldly;
using Xunit;
using static Harmony.Integrations.SourceControl.IntegrationTests.Harness.GitHubDeliveries;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Webhooks
{
    /// <summary>
    /// A webhook delivery is processed only when its <c>X-Hub-Signature-256</c> is the HMAC-SHA256 of the body under
    /// the configured secret (#40).
    /// </summary>
    [Trait("Bug", "40")]
    public sealed class WebhookSignatureTests : IAsyncDisposable
    {
        private const string Secret = "test-webhook-secret";

        private readonly SourceControlFactory factory = SourceControlFactory.WithSecret(Secret);
        private readonly long repositoryId = NewRepositoryId();

        public static TheoryData<string> BadSignatures => new()
        {
            "missing",
            "other secret",
            "body changed after signing",
            "sha1 instead of sha256",
            "not hex",
            "no algorithm prefix",
        };

        [Theory]
        [MemberData(nameof(BadSignatures))]
        public async Task Push_WithBadSignature_IsRefusedWith401_AndNotProcessed(string badSignature)
        {
            var body = Push(repositoryId, "HAR-1-add-tests", "c0ffee01");
            var signature = badSignature switch
            {
                "missing" => null,
                "other secret" => Sign("another-secret", body),
                "body changed after signing" => Sign(Secret, Push(repositoryId, "HAR-2-other", "c0ffee01")),
                "sha1 instead of sha256" => "sha1=" + Sign(Secret, body)["sha256=".Length..^24],
                "not hex" => "sha256=" + new string('z', 64),
                "no algorithm prefix" => Sign(Secret, body)["sha256=".Length..],
                _ => throw new ArgumentOutOfRangeException(nameof(badSignature)),
            };

            var response = await factory.CreateHttpsClient()
                .SendAsync(Delivery("push", body, signature), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            factory.Mediator.Received.ShouldBeEmpty();
        }

        [Fact]
        public async Task Ping_WithoutSignature_IsRefusedWith401()
        {
            var response = await factory.CreateHttpsClient()
                .SendAsync(Delivery("ping", Ping(repositoryId), signature: null), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Ping_Signed_IsAccepted()
        {
            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, "ping", Ping(repositoryId)), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Push_Signed_IsProcessed()
        {
            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, "push", Push(repositoryId, "HAR-1-add-tests", "c0ffee01")), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var push = factory.Mediator.Received.ShouldHaveSingleItem().ShouldBeOfType<CreatePushCommand>();
            push.Repository.RepositoryId.ShouldBe(repositoryId.ToString());
            push.HeadCommit.Id.ShouldBe("c0ffee01");
        }

        [Fact]
        public async Task Push_WhenNoSecretIsConfigured_IsRefusedWith503_AndNotProcessed()
        {
            await using var unconfigured = SourceControlFactory.WithSecret(secret: null);
            var body = Push(repositoryId, "HAR-1-add-tests", "c0ffee01");

            // Signed or not, nothing can be verified without a secret.
            var unsigned = await unconfigured.CreateHttpsClient()
                .SendAsync(Delivery("push", body, signature: null), TestContext.Current.CancellationToken);
            var signed = await unconfigured.CreateHttpsClient()
                .SendAsync(Signed(Secret, "push", body), TestContext.Current.CancellationToken);

            unsigned.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            signed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            unconfigured.Mediator.Received.ShouldBeEmpty();
        }

        public ValueTask DisposeAsync() => factory.DisposeAsync();
    }
}
