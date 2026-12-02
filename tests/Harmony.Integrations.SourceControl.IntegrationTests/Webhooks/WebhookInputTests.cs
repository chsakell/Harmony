using System.Net;
using Harmony.Integrations.SourceControl.IntegrationTests.Harness;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;
using static Harmony.Integrations.SourceControl.IntegrationTests.Harness.GitHubDeliveries;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Webhooks
{
    /// <summary>
    /// Input the webhook must reject instead of failing later (#40, pre-PR review): a lock timeout that
    /// <see cref="SemaphoreSlim.WaitAsync(TimeSpan)"/> cannot take, and signed payloads that lack the parts the
    /// commands are built from.
    /// </summary>
    [Trait("Bug", "40")]
    public sealed class WebhookInputTests
    {
        private const string Secret = "test-webhook-secret";

        [Theory]
        [InlineData("-00:00:05")]
        [InlineData("30.00:00:00")]
        public async Task Startup_WithAnUnusableLockTimeout_Fails(string lockTimeout)
        {
            await using var factory = new SourceControlFactory(new Dictionary<string, string?>
            {
                [SourceControlFactory.WebhookSecretSetting] = Secret,
                [SourceControlFactory.WebhookLockTimeoutSetting] = lockTimeout,
            });

            var failure = Should.Throw<OptionsValidationException>(() => factory.CreateHttpsClient());

            failure.Message.ShouldContain("WebhookLockTimeout");
        }

        public static TheoryData<string, string> IncompletePayloads => new()
        {
            { "push", """{"ref":"refs/heads/main","deleted":false,"commits":[]}""" },
            { "push", """{"repository":{"id":1,"name":"r","full_name":"o/r","html_url":"https://github.com/o/r"},"deleted":false}""" },
            { "create", """{"ref":"main","ref_type":"branch"}""" },
            { "pull_request", """{"action":"opened","repository":{"id":1,"name":"r","full_name":"o/r","html_url":"https://github.com/o/r"},"pull_request":{"id":1}}""" },
            { "push", "null" },
        };

        [Theory]
        [MemberData(nameof(IncompletePayloads))]
        public async Task SignedPayload_WithoutRepositoryRefOrBranches_IsRefusedWith400_AndNotProcessed(string eventName, string body)
        {
            await using var factory = SourceControlFactory.WithSecret(Secret);

            var response = await factory.CreateHttpsClient()
                .SendAsync(Signed(Secret, eventName, body), TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            factory.Mediator.Received.ShouldBeEmpty();
        }
    }
}
