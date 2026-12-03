using System.Net;
using System.Text;
using System.Text.Json;
using Blazored.LocalStorage;
using Harmony.Application.Requests.Identity;
using Harmony.Client.Infrastructure.Managers.SignalR;
using AuthenticationManager = Harmony.Client.Infrastructure.Managers.Identity.Authentication.AuthenticationManager;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Managers
{
    /// <summary>What the sign-in page gets back from a sign-in the Api refused (spec #44).</summary>
    public class AuthenticationManagerLoginTests
    {
        private const string Limited = "Too many sign-in attempts. Try again later.";

        [Fact]
        [Trait("Requirement", "FR-344")]
        public async Task Login429Envelope_ReturnsServerMessage()
        {
            var body = JsonSerializer.Serialize(Result.Fail(Limited), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            using var httpClient = new HttpClient(new FixedResponse(HttpStatusCode.TooManyRequests, body))
            {
                BaseAddress = new Uri("https://gateway.test/"),
            };
            var manager = new AuthenticationManager(httpClient, Substitute.For<IHubSubscriptionManager>(),
                Substitute.For<ILocalStorageService>(), Substitute.For<AuthenticationStateProvider>(),
                Substitute.For<IStringLocalizer<AuthenticationManager>>());

            var result = await manager.Login(new TokenRequest { Email = "user@example.test", Password = "a-long-enough-password" });

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([Limited]);
        }

        private sealed class FixedResponse(HttpStatusCode status, string body) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                });
        }
    }
}
