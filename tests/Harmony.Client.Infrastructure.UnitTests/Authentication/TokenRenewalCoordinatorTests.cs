using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using Blazored.LocalStorage;
using Harmony.Client.Infrastructure.Authentication;
using Harmony.Client.Infrastructure.Managers.Identity.Authentication;
using Harmony.Shared.Storage;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MudBlazor;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Authentication
{
    /// <summary>How the client renews its access token before a request (spec #44, US5).</summary>
    public class TokenRenewalCoordinatorTests
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        private readonly ConcurrentDictionary<string, string> storage = new();
        private readonly IAuthenticationManager authentication = Substitute.For<IAuthenticationManager>();
        private readonly ISnackbar snackbar = Substitute.For<ISnackbar>();
        private readonly RecordingNavigationManager navigation = new();
        private readonly List<TimeSpan> delays = [];
        private Func<Task> onDelay = () => Task.CompletedTask;
        private int renewals;

        [Theory]
        [Trait("Requirement", "FR-358")]
        [InlineData(50)]
        [InlineData(-30)]
        public async Task ExpiresIn50Seconds_RenewsFirst(int expiresInSeconds)
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(expiresInSeconds)), "renewal-1");
            var renewed = TokenExpiringIn(TimeSpan.FromMinutes(15));
            RenewWith(renewed, "renewal-2");

            var token = await CreateCoordinator().EnsureFreshTokenAsync();

            token.ShouldBe(renewed);
            renewals.ShouldBe(1);
        }

        [Fact]
        [Trait("Requirement", "FR-358")]
        public async Task ExpiresIn2Minutes_DoesNotRenew()
        {
            var current = TokenExpiringIn(TimeSpan.FromMinutes(2));
            Store(current, "renewal-1");

            var token = await CreateCoordinator().EnsureFreshTokenAsync();

            token.ShouldBe(current);
            renewals.ShouldBe(0);
        }

        [Fact]
        [Trait("Requirement", "FR-340")]
        public async Task TwentyConcurrent_OneRenewalAllGetNewToken()
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(30)), "renewal-1");
            var renewed = TokenExpiringIn(TimeSpan.FromMinutes(15));
            var response = new TaskCompletionSource();
            RenewWith(renewed, "renewal-2", response.Task);
            var coordinator = CreateCoordinator();

            var requests = Enumerable.Range(0, 20).Select(_ => Task.Run(coordinator.EnsureFreshTokenAsync)).ToList();
            await WaitUntilAsync(() => renewals == 1);
            response.SetResult();
            var tokens = await Task.WhenAll(requests);

            renewals.ShouldBe(1);
            tokens.ShouldAllBe(token => token == renewed);
        }

        [Fact]
        [Trait("Requirement", "NFR-310")]
        public async Task TwentyConcurrentRepeatedTen_ZeroSignOuts()
        {
            var coordinator = CreateCoordinator();
            for (var round = 1; round <= 10; round++)
            {
                Store(TokenExpiringIn(TimeSpan.FromSeconds(10)), $"renewal-{round}");
                var renewed = TokenExpiringIn(TimeSpan.FromMinutes(15));
                RenewWith(renewed, $"renewal-{round}-next", Task.Delay(20, TestContext.Current.CancellationToken));

                var tokens = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(coordinator.EnsureFreshTokenAsync)));

                tokens.ShouldAllBe(token => token == renewed, $"round {round}");
            }

            renewals.ShouldBe(10);
            await authentication.DidNotReceive().Logout();
            navigation.Visited.ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-341")]
        public async Task Refused_StorageHasNewerToken_UsesItStaysSignedIn()
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(30)), "renewal-1");
            Refuse();
            var otherTab = TokenExpiringIn(TimeSpan.FromMinutes(15));
            onDelay = () =>
            {
                // The other tab's renewal lands while this one waits after its refusal.
                if (delays.Count == 2)
                {
                    Store(otherTab, "renewal-from-other-tab");
                }

                return Task.CompletedTask;
            };

            var token = await CreateCoordinator().EnsureFreshTokenAsync();

            token.ShouldBe(otherTab);
            delays.ShouldBe([TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500)]);
            await authentication.DidNotReceive().Logout();
            navigation.Visited.ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-342")]
        public async Task Refused_NoNewerToken_SignsOutOnceOneMessageStartPage()
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(30)), "renewal-1");
            var response = new TaskCompletionSource();
            Refuse(response.Task);
            var coordinator = CreateCoordinator();

            var requests = Enumerable.Range(0, 5).Select(_ => Task.Run(coordinator.EnsureFreshTokenAsync)).ToList();
            await WaitUntilAsync(() => renewals == 1);
            response.SetResult();
            var tokens = await Task.WhenAll(requests);

            tokens.ShouldAllBe(token => token == null);
            renewals.ShouldBe(1);
            delays.ShouldBe([TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500)]);
            await authentication.Received(1).Logout();
            SnackbarMessages().ShouldBe(["You are Logged Out."]);
            navigation.Visited.ShouldBe(["https://localhost/"]);
        }

        /// <summary>
        /// A renewal that cannot complete (network error, HttpClient timeout, unreadable response) counts as a
        /// refusal, so the request gets null and the user is signed out, instead of the request throwing.
        /// </summary>
        [Theory]
        [Trait("Requirement", "FR-342")]
        [InlineData("network")]
        [InlineData("timeout")]
        [InlineData("unreadable")]
        public async Task RenewalFails_NoNewerToken_SignsOutOnce(string failure)
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(30)), "renewal-1");
            Exception exception = failure switch
            {
                "network" => new HttpRequestException("unreachable"),
                "timeout" => new TaskCanceledException("timed out"),
                _ => new System.Text.Json.JsonException("not json"),
            };
            authentication.RenewAsync(Arg.Any<string>(), Arg.Any<string>()).Returns<Task<string?>>(_ =>
            {
                Interlocked.Increment(ref renewals);
                throw exception;
            });
            var token = await CreateCoordinator().EnsureFreshTokenAsync();

            token.ShouldBeNull();
            renewals.ShouldBe(1);
            await authentication.Received(1).Logout();
            SnackbarMessages().ShouldBe(["You are Logged Out."]);
        }

        [Fact]
        [Trait("Requirement", "FR-343")]
        public async Task Renewed_ShowsNoMessage()
        {
            Store(TokenExpiringIn(TimeSpan.FromSeconds(30)), "renewal-1");
            RenewWith(TokenExpiringIn(TimeSpan.FromMinutes(15)), "renewal-2");

            await CreateCoordinator().EnsureFreshTokenAsync();

            snackbar.ReceivedCalls().ShouldBeEmpty();
        }

        private TokenRenewalCoordinator CreateCoordinator()
        {
            var localStorage = Substitute.For<ILocalStorageService>();
            localStorage.GetItemAsync<string>(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => new ValueTask<string?>(storage.GetValueOrDefault(call.ArgAt<string>(0))));
            var localizer = Substitute.For<IStringLocalizer<TokenRenewalCoordinator>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.ArgAt<string>(0), call.ArgAt<string>(0)));

            return new TokenRenewalCoordinator(localStorage, authentication, snackbar, navigation, localizer, new FixedClock(Now),
                delay =>
                {
                    lock (delays)
                    {
                        delays.Add(delay);
                    }

                    return onDelay();
                });
        }

        private void Store(string accessToken, string renewalToken)
        {
            storage[StorageConstants.Local.AuthToken] = accessToken;
            storage[StorageConstants.Local.RefreshToken] = renewalToken;
        }

        /// <summary>The Api accepts the renewal: the manager stores the new tokens, as the real one does.</summary>
        private void RenewWith(string accessToken, string renewalToken, Task? response = null)
        {
            authentication.RenewAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(async _ =>
            {
                Interlocked.Increment(ref renewals);
                await (response ?? Task.CompletedTask);
                Store(accessToken, renewalToken);
                return accessToken;
            });
        }

        /// <summary>The Api refuses the renewal.</summary>
        private void Refuse(Task? response = null)
        {
            authentication.RenewAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(async _ =>
            {
                Interlocked.Increment(ref renewals);
                await (response ?? Task.CompletedTask);
                return (string?)null;
            });
        }

        private IEnumerable<string> SnackbarMessages() =>
            snackbar.ReceivedCalls()
                .Where(call => call.GetMethodInfo().Name == nameof(ISnackbar.Add))
                .Select(call => call.GetArguments()[0]?.ToString() ?? string.Empty);

        private static string TokenExpiringIn(TimeSpan lifetime) =>
            new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
                claims: [new System.Security.Claims.Claim("jti", Guid.NewGuid().ToString())],
                expires: (Now + lifetime).UtcDateTime));

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (var attempt = 0; attempt < 500 && !condition(); attempt++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            condition().ShouldBeTrue();
            // Give the other callers time to reach the shared renewal.
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        private sealed class FixedClock(DateTimeOffset now) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }

        private sealed class RecordingNavigationManager : NavigationManager
        {
            public RecordingNavigationManager() => Initialize("https://localhost/", "https://localhost/");

            public List<string> Visited { get; } = [];

            protected override void NavigateToCore(string uri, NavigationOptions options) =>
                Visited.Add(ToAbsoluteUri(uri).ToString());
        }
    }
}
