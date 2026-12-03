using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Responses;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Permission;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// Per-device sessions behind <c>POST api/identity/token</c> and <c>POST api/identity/token/refresh</c>
    /// (spec #44, US3). Tests on the run's host age a session by editing its row; the idle and absolute expiry tests
    /// move a <see cref="TestClock"/> on their own host (<see cref="SessionClockTests"/>).
    /// </summary>
    public class SessionTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-320")]
        public async Task SignIn_TokenLifetime900Seconds()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "lifetime");
            using var client = api.CreateClient();

            var token = new JwtSecurityTokenHandler().ReadJwtToken((await client.SignInAsync(user)).Token);

            var issuedAt = long.Parse(token.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Iat).Value);
            var expires = long.Parse(token.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Exp).Value);
            (expires - issuedAt).ShouldBe(900);
        }

        [Fact]
        [Trait("Requirement", "FR-321")]
        public async Task SignIn_TwoDevices_BothRenew()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "twodevices");
            using var client = api.CreateClient();
            var deviceA = await client.SignInAsync(user);
            var deviceB = await client.SignInAsync(user);

            (await RenewAsync(client, deviceA)).Succeeded.ShouldBeTrue();
            (await RenewAsync(client, deviceB)).Succeeded.ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-322")]
        [Trait("Requirement", "NFR-305")]
        public async Task SignIn_TenWithOneExpired_NoneEndedForCap()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "tenexpired");
            using var client = api.CreateClient();
            var signIns = new List<TokenResponse>();
            for (var index = 0; index < 10; index++)
            {
                signIns.Add(await client.SignInAsync(user));
            }

            await ExpireAsync(api.Services, signIns[3].RefreshToken);

            var eleventh = await client.SignInAsync(user);

            (await SessionCountAsync(api.Services, user.Id)).ShouldBe(10);
            foreach (var live in signIns.Where((_, index) => index != 3).Append(eleventh))
            {
                (await RenewAsync(client, live)).Succeeded.ShouldBeTrue("no live session is ended for the cap");
            }
        }

        [Fact]
        [Trait("Requirement", "FR-322")]
        [Trait("Requirement", "NFR-305")]
        public async Task SignIn_TenLive_LeastRecentlyUsedEnded()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "tenlive");
            using var client = api.CreateClient();
            var signIns = new List<TokenResponse>();
            for (var index = 0; index < 10; index++)
            {
                signIns.Add(await client.SignInAsync(user));
            }

            // The fifth session is the least recently used, whatever order the sign-ins ran in.
            await UpdateSessionAsync(api.Services, signIns[4].RefreshToken,
                session => session.LastUsedUtc = DateTime.UtcNow.AddDays(-1));

            var eleventh = await client.SignInAsync(user);

            (await RenewAsync(client, signIns[4])).Succeeded.ShouldBeFalse("the least recently used session ends");
            foreach (var live in signIns.Where((_, index) => index != 4).Append(eleventh))
            {
                (await RenewAsync(client, live)).Succeeded.ShouldBeTrue();
            }
        }

        [Fact]
        [Trait("Requirement", "FR-323")]
        public async Task Renew_PermissionChanged_NewTokenReflectsIt()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "permchange");
            var role = $"renewal-{Guid.NewGuid():N}"[..20];
            await RoleAsync(api.Services, user, role, add: Permissions.Roles.View, remove: null);
            using var client = api.CreateClient();
            var signedIn = await client.SignInAsync(user);
            await RoleAsync(api.Services, user, role, add: Permissions.Roles.Create, remove: Permissions.Roles.View);

            var renewed = await RenewAsync(client, signedIn);

            renewed.Succeeded.ShouldBeTrue(string.Join("; ", renewed.Messages));
            var permissions = new JwtSecurityTokenHandler().ReadJwtToken(renewed.Data.Token).Claims
                .Where(claim => claim.Type == ApplicationClaimTypes.Permission).Select(claim => claim.Value).ToList();
            permissions.ShouldContain(Permissions.Roles.Create);
            permissions.ShouldNotContain(Permissions.Roles.View);
            renewed.Data.RefreshToken.ShouldNotBeNullOrEmpty();
            renewed.Data.RefreshToken.ShouldNotBe(signedIn.RefreshToken);
        }

        [Fact]
        [Trait("Requirement", "FR-355")]
        public async Task Renew_PreviousToken_RefusedCurrentStillRenews()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "rotation");
            using var client = api.CreateClient();
            var signedIn = await client.SignInAsync(user);
            var renewed = (await RenewAsync(client, signedIn)).Data;

            var replayed = await RenewAsync(client, signedIn);

            replayed.Succeeded.ShouldBeFalse();
            replayed.Messages.ShouldBe(["Invalid Client Token."]);
            (await RenewAsync(client, renewed)).Succeeded.ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-326")]
        public async Task Renew_InactiveUser_RefusedLockedUserRenews()
        {
            var api = await host.GetAsync();
            var inactive = await TestUsers.CreateAsync(api.Services, "inactive");
            var locked = await TestUsers.CreateAsync(api.Services, "locked");
            using var client = api.CreateClient();
            var inactiveSession = await client.SignInAsync(inactive);
            var lockedSession = await client.SignInAsync(locked);
            await ChangeUserAsync(api.Services, inactive.Id, user => user.IsActive = false);
            await ChangeUserAsync(api.Services, locked.Id, user => user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1));

            var refused = await RenewAsync(client, inactiveSession);
            var renewed = await RenewAsync(client, lockedSession);

            refused.Succeeded.ShouldBeFalse();
            refused.Messages.ShouldBe(["Invalid Client Token."]);
            (await SessionCountAsync(api.Services, inactive.Id)).ShouldBe(0, "a refused renewal of an inactive account ends the session");
            renewed.Succeeded.ShouldBeTrue("a locked account still renews");
        }

        public static TheoryData<string> BadRenewals =>
        [
            "a: no body",
            "b: malformed access token",
            "c: access token signed with another key",
            "d: another user's access token",
            "e: unknown renewal token",
        ];

        [Theory]
        [Trait("Requirement", "FR-327")]
        [MemberData(nameof(BadRenewals))]
        public async Task Renew_BadInputs_Return200InvalidClientToken(string kind)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "badrenewal");
            var other = await TestUsers.CreateAsync(api.Services, "otheruser");
            using var client = api.CreateClient();
            var signedIn = await client.SignInAsync(user);
            var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

            using var response = kind switch
            {
                "a: no body" => await client.PostAsync(IdentityClient.RefreshPath, content: null, TestContext.Current.CancellationToken),
                "b: malformed access token" => await client.PostRefreshAsync("not-a-token", signedIn.RefreshToken),
                "c: access token signed with another key" => await client.PostRefreshAsync(TestTokens.ForKey(user, otherKey), signedIn.RefreshToken),
                "d: another user's access token" => await client.PostRefreshAsync((await client.SignInAsync(other)).Token, signedIn.RefreshToken),
                "e: unknown renewal token" => await client.PostRefreshAsync(signedIn.Token, "unknown-renewal-token"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };

            ((int)response.StatusCode).ShouldBe(200);
            var result = await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe(["Invalid Client Token."]);
        }

        [Fact]
        [Trait("Requirement", "NFR-302")]
        public async Task Session_StoresOnlyHash()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "hashonly");
            using var client = api.CreateClient();

            var signedIn = await client.SignInAsync(user);

            Base64UrlDecodedLength(signedIn.RefreshToken).ShouldBeGreaterThanOrEqualTo(32, "at least 256 bits");
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var session = await context.UserSessions.AsNoTracking().SingleAsync(row => row.UserId == user.Id, TestContext.Current.CancellationToken);
            session.TokenHash.ShouldBe(Hash(signedIn.RefreshToken));
            var stored = await context.Users.AsNoTracking().SingleAsync(row => row.Id == user.Id, TestContext.Current.CancellationToken);
            stored.RefreshToken.ShouldBeNull("the renewal token is no longer stored on the user");
        }

        internal static async Task<Result<TokenResponse>> RenewAsync(HttpClient client, TokenResponse tokens)
        {
            using var response = await client.PostRefreshAsync(tokens.Token, tokens.RefreshToken);
            ((int)response.StatusCode).ShouldBe(200);
            return (await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        }

        /// <summary>The stored form of a renewal token: upper-case hex SHA-256 of its UTF-8 bytes (NFR-302).</summary>
        internal static string Hash(string renewalToken) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(renewalToken)));

        internal static async Task<int> SessionCountAsync(IServiceProvider services, string userId)
        {
            using var scope = services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<HarmonyContext>().UserSessions
                .CountAsync(row => row.UserId == userId, TestContext.Current.CancellationToken);
        }

        internal static Task ExpireAsync(IServiceProvider services, string renewalToken) =>
            UpdateSessionAsync(services, renewalToken, session =>
            {
                session.LastUsedUtc = DateTime.UtcNow.AddDays(-8);
                session.IdleExpiresUtc = DateTime.UtcNow.AddMinutes(-1);
            });

        internal static async Task UpdateSessionAsync(IServiceProvider services, string renewalToken, Action<UserSession> change)
        {
            using var scope = services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var hash = Hash(renewalToken);
            var session = await context.UserSessions.SingleAsync(row => row.TokenHash == hash, TestContext.Current.CancellationToken);
            change(session);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task ChangeUserAsync(IServiceProvider services, string userId, Action<HarmonyUser> change)
        {
            using var scope = services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
            var user = (await users.FindByIdAsync(userId)).ShouldNotBeNull();
            change(user);
            (await users.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        }

        /// <summary>Gives <paramref name="user"/> the role <paramref name="roleName"/> and changes its permissions.</summary>
        private static async Task RoleAsync(IServiceProvider services, TestUser user, string roleName, string add, string? remove)
        {
            using var scope = services.CreateScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<HarmonyRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
            var role = await roles.FindByNameAsync(roleName);
            if (role is null)
            {
                (await roles.CreateAsync(new HarmonyRole(roleName, "renewal test"))).Succeeded.ShouldBeTrue();
                role = (await roles.FindByNameAsync(roleName)).ShouldNotBeNull();
                (await users.AddToRoleAsync((await users.FindByIdAsync(user.Id)).ShouldNotBeNull(), roleName)).Succeeded.ShouldBeTrue();
            }

            (await roles.AddClaimAsync(role, new System.Security.Claims.Claim(ApplicationClaimTypes.Permission, add))).Succeeded.ShouldBeTrue();
            if (remove is not null)
            {
                (await roles.RemoveClaimAsync(role, new System.Security.Claims.Claim(ApplicationClaimTypes.Permission, remove))).Succeeded.ShouldBeTrue();
            }
        }

        private static int Base64UrlDecodedLength(string value) => Microsoft.IdentityModel.Tokens.Base64UrlEncoder.DecodeBytes(value).Length;
    }
}
