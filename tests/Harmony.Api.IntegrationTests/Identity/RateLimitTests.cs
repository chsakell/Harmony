using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Requests.Identity;
using Harmony.Shared.Wrapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// The sign-in rate limit per client address and how the Api finds that address (spec #44, FR-330, FR-331). Each
    /// test starts its own host with the default limit of 10 a minute.
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class RateLimitTests(ApiTestHost host)
    {
        private const string Limited = "Too many sign-in attempts. Try again later.";
        private const string GatewayNetwork = "10.0.0.0/24";
        private const string Gateway = "10.0.0.5";

        [Fact]
        [Trait("Requirement", "FR-330")]
        public async Task EleventhRequest_429RetryAfter1To60_NoCount_OtherAddressServed()
        {
            var factory = await CreateFactoryAsync();
            var user = await TestUsers.CreateAsync(factory.Services, "ratelimit");
            using var client = factory.CreateApiClient();
            const string address = "203.0.113.10";

            for (var request = 1; request <= 10; request++)
            {
                using var served = await client.SignInFromAsync(address, $"unknown{request}@matrix.test", "any-password");
                ((int)served.StatusCode).ShouldBe(200, $"request {request}");
            }

            using (var refused = await client.SignInFromAsync(address, user.Email, "wrong-password"))
            {
                await ShouldBeLimitedAsync(refused);
            }

            (await SignInTests.ReadUserAsync(factory.Services, user.Id)).AccessFailedCount.ShouldBe(0);
            factory.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Information && entry.Message.Contains(address));

            using var other = await client.SignInFromAsync("203.0.113.11", user.Email, "wrong-password");
            ((int)other.StatusCode).ShouldBe(200);
            (await SignInTests.ReadUserAsync(factory.Services, user.Id)).AccessFailedCount.ShouldBe(1);
        }

        [Fact]
        [Trait("Requirement", "FR-331")]
        public async Task TrustedProxy_UsesFirstUntrustedFromRight()
        {
            var factory = await CreateFactoryAsync(GatewayNetwork);
            using var client = factory.CreateApiClient();

            for (var request = 1; request <= 10; request++)
            {
                using var served = await client.SignInFromAsync(Gateway, "unknown@matrix.test", "any-password", "198.51.100.9, 203.0.113.7");
                ((int)served.StatusCode).ShouldBe(200, $"request {request}");
            }

            using (var refused = await client.SignInFromAsync(Gateway, "unknown@matrix.test", "any-password", "198.51.100.9, 203.0.113.7"))
            {
                await ShouldBeLimitedAsync(refused);
            }

            using var leftmost = await client.SignInFromAsync(Gateway, "unknown@matrix.test", "any-password", "198.51.100.9");
            ((int)leftmost.StatusCode).ShouldBe(200, "198.51.100.9 is not the client address of the refused requests");
            using var otherClient = await client.SignInFromAsync(Gateway, "unknown@matrix.test", "any-password", "203.0.113.7, 203.0.113.8");
            ((int)otherClient.StatusCode).ShouldBe(200, "the gateway itself is not the client address");
        }

        [Fact]
        [Trait("Requirement", "FR-331")]
        public async Task UntrustedConnection_IgnoresHeader()
        {
            var factory = await CreateFactoryAsync(GatewayNetwork);
            using var client = factory.CreateApiClient();
            const string untrusted = "192.0.2.50";

            for (var request = 1; request <= 10; request++)
            {
                using var served = await client.SignInFromAsync(untrusted, "unknown@matrix.test", "any-password", $"203.0.113.{request}");
                ((int)served.StatusCode).ShouldBe(200, $"request {request}");
            }

            using (var refused = await client.SignInFromAsync(untrusted, "unknown@matrix.test", "any-password", "203.0.113.99"))
            {
                await ShouldBeLimitedAsync(refused);
            }

            using var named = await client.SignInFromAsync("203.0.113.99", "unknown@matrix.test", "any-password");
            ((int)named.StatusCode).ShouldBe(200);
        }

        private async Task<HarmonyApiFactory> CreateFactoryAsync(string? trustedProxy = null)
        {
            var api = await host.GetAsync();
            return api.CreateFactory(Environments.Production, settings =>
            {
                settings.Remove("IdentityConfiguration:SignInRequestsPerMinute");
                if (trustedProxy is not null)
                {
                    settings["IdentityConfiguration:TrustedProxies:0"] = trustedProxy;
                }
            });
        }

        private static async Task ShouldBeLimitedAsync(HttpResponseMessage response)
        {
            ((int)response.StatusCode).ShouldBe(429);
            var retryAfter = response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull();
            retryAfter.TotalSeconds.ShouldBeInRange(1, 60);
            (retryAfter.TotalSeconds % 1).ShouldBe(0);
            var result = await response.Content.ReadFromJsonAsync<Result>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([Limited]);
        }
    }

    internal static class ClientAddresses
    {
        /// <summary>A sign-in whose connection comes from <paramref name="address"/>, with an optional <c>X-Forwarded-For</c>.</summary>
        public static Task<HttpResponseMessage> SignInFromAsync(this HttpClient client, string address, string email, string password,
            string? forwardedFor = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, IdentityClient.SignInPath)
            {
                Content = JsonContent.Create(new TokenRequest { Email = email, Password = password }),
            };
            request.Headers.Add(RemoteAddressStartupFilter.HeaderName, address);
            if (forwardedFor is not null)
            {
                request.Headers.Add("X-Forwarded-For", forwardedFor);
            }

            return client.SendAsync(request, TestContext.Current.CancellationToken);
        }
    }
}
