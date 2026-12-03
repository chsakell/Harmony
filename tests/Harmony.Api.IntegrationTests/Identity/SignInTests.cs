using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Responses;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.User;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// What a sign-in through <c>POST api/identity/token</c> returns (spec #44). The shared host runs outside
    /// Development, with the default lockout settings: 5 attempts, 15 minutes.
    /// </summary>
    public class SignInTests(ApiTestHost host)
    {
        internal const string GenericFailure =
            "The email or password is incorrect, or the account is temporarily locked after too many failed attempts.";

        [Fact]
        [Trait("Requirement", "FR-305")]
        public async Task Token_SignIn_HasIssuerAudienceHs256()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "signin");
            using var client = api.CreateClient();

            var tokens = await client.SignInAsync(user);

            var token = new JwtSecurityTokenHandler().ReadJwtToken(tokens.Token);
            token.Issuer.ShouldBe(TestTokens.Issuer);
            token.Audiences.ShouldBe([TestTokens.Audience]);
            token.Header.Alg.ShouldBe(SecurityAlgorithms.HmacSha256);
        }

        [Theory]
        [Trait("Requirement", "FR-333")]
        [InlineData(true)]
        [InlineData(false)]
        public async Task FifthFailure_LocksFor15MinutesCountZero(bool lockoutEnabled)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "lockout");
            await UpdateUserAsync(api.Services, user.Id, (account, _) => account.LockoutEnabled = lockoutEnabled);
            using var client = api.CreateClient();

            for (var attempt = 1; attempt <= 4; attempt++)
            {
                await client.ShouldFailGenericallyAsync(user.Email, "wrong-password");
            }

            var counted = await ReadUserAsync(api.Services, user.Id);
            counted.AccessFailedCount.ShouldBe(4);
            counted.LockoutEnd.ShouldBeNull();

            var before = DateTimeOffset.UtcNow;
            await client.ShouldFailGenericallyAsync(user.Email, "wrong-password");
            var after = DateTimeOffset.UtcNow;

            var locked = await ReadUserAsync(api.Services, user.Id);
            locked.AccessFailedCount.ShouldBe(0);
            locked.LockoutEnd.ShouldNotBeNull().ShouldBeInRange(
                before.AddMinutes(15).AddSeconds(-1), after.AddMinutes(15).AddSeconds(1));
            await client.ShouldFailGenericallyAsync(user.Email, user.Password);
        }

        [Fact]
        [Trait("Requirement", "FR-334")]
        public async Task Locked_CorrectPassword_GenericNoCountLockUnchanged()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "locked");
            await UpdateUserAsync(api.Services, user.Id, (account, _) =>
            {
                account.AccessFailedCount = 2;
                account.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10);
            });
            var lockEnd = (await ReadUserAsync(api.Services, user.Id)).LockoutEnd;
            using var client = api.CreateClient();

            await client.ShouldFailGenericallyAsync(user.Email, user.Password);

            var after = await ReadUserAsync(api.Services, user.Id);
            after.AccessFailedCount.ShouldBe(2);
            after.LockoutEnd.ShouldBe(lockEnd);
        }

        [Fact]
        [Trait("Requirement", "FR-335")]
        public async Task UnknownWrongLocked_IdenticalAnswers()
        {
            var api = await host.GetAsync();
            var wrong = await TestUsers.CreateAsync(api.Services, "wrongpassword");
            var locked = await TestUsers.CreateAsync(api.Services, "lockedanswer");
            await UpdateUserAsync(api.Services, locked.Id, (account, _) => account.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10));
            using var client = api.CreateClient();

            var answers = new List<(int Status, string Body)>
            {
                await client.SignInRawAsync($"unknown{Guid.NewGuid():N}@matrix.test", "any-password"),
                await client.SignInRawAsync(wrong.Email, "wrong-password"),
                await client.SignInRawAsync(locked.Email, locked.Password),
            };

            answers.Select(answer => answer.Status).ShouldAllBe(status => status == 200);
            answers.Select(answer => answer.Body).Distinct().Count().ShouldBe(1, string.Join(" | ", answers.Select(answer => answer.Body)));
            answers[0].Body.ShouldContain(GenericFailure);
        }

        [Theory]
        [Trait("Requirement", "FR-356")]
        [InlineData(true)]
        [InlineData(false)]
        public async Task CorrectPassword_ResetsCountAlsoWhenInactive(bool active)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "resetcount");
            await UpdateUserAsync(api.Services, user.Id, (account, _) =>
            {
                account.AccessFailedCount = 3;
                account.IsActive = active;
            });
            using var client = api.CreateClient();

            using var response = await client.PostSignInAsync(user.Email, user.Password);

            ((int)response.StatusCode).ShouldBe(200);
            (await ReadUserAsync(api.Services, user.Id)).AccessFailedCount.ShouldBe(0);
        }

        [Theory]
        [Trait("Requirement", "FR-336")]
        [InlineData("inactive", "User Not Active. Please contact the administrator.")]
        [InlineData("unconfirmed", "E-Mail not confirmed.")]
        public async Task InactiveOrUnconfirmed_MessagesOnlyAfterCorrectPassword(string kind, string message)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, kind);
            await UpdateUserAsync(api.Services, user.Id, (account, _) =>
            {
                account.IsActive = kind != "inactive";
                account.EmailConfirmed = kind != "unconfirmed";
            });
            using var client = api.CreateClient();

            await client.ShouldFailGenericallyAsync(user.Email, "wrong-password");

            using var response = await client.PostSignInAsync(user.Email, user.Password);
            ((int)response.StatusCode).ShouldBe(200);
            var result = await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([message]);
            result.Data?.Token.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-339")]
        public async Task ExistingEightCharPassword_SignsIn()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "eightchars");
            var password = Guid.NewGuid().ToString("N")[..8];
            await SetPasswordHashAsync(api.Services, user.Id, password);
            using var client = api.CreateClient();

            await client.SignInAsync(user with { Password = password });
        }

        [Fact]
        [Trait("Requirement", "FR-316")]
        public async Task PublishedPasswordOutsideDevelopment_GenericAndCounted()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "published");
            await SetPasswordHashAsync(api.Services, user.Id, UserConstants.DefaultPassword);
            using var client = api.CreateClient();

            await client.ShouldFailGenericallyAsync(user.Email, UserConstants.DefaultPassword);

            (await ReadUserAsync(api.Services, user.Id)).AccessFailedCount.ShouldBe(1);
        }

        [Theory]
        [Trait("Requirement", "NFR-304")]
        [InlineData("unknown account")]
        [InlineData("wrong password")]
        [InlineData("locked account")]
        [InlineData("published password")]
        public async Task GenericFailures_OneHashVerificationEach(string kind)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "hashcount");
            using var client = api.CreateClient();
            var password = $"{kind}-{Guid.NewGuid():N}";

            Func<int> verifications;
            switch (kind)
            {
                case "unknown account":
                    await client.ShouldFailGenericallyAsync($"unknown{Guid.NewGuid():N}@matrix.test", password);
                    verifications = () => api.PasswordHashes.Count(password);
                    break;
                case "wrong password":
                    await client.ShouldFailGenericallyAsync(user.Email, password);
                    verifications = () => api.PasswordHashes.Count(user.Id, password);
                    break;
                case "locked account":
                    await UpdateUserAsync(api.Services, user.Id, (account, _) => account.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10));
                    await client.ShouldFailGenericallyAsync(user.Email, user.Password);
                    verifications = () => api.PasswordHashes.Count(user.Id, user.Password);
                    break;
                case "published password":
                    await SetPasswordHashAsync(api.Services, user.Id, UserConstants.DefaultPassword);
                    await client.ShouldFailGenericallyAsync(user.Email, UserConstants.DefaultPassword);
                    verifications = () => api.PasswordHashes.Count(user.Id, UserConstants.DefaultPassword);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }

            verifications().ShouldBe(1);
        }

        /// <summary>Changes the account through the host's <c>UserManager</c>, without its password validators.</summary>
        internal static async Task UpdateUserAsync(IServiceProvider services, string userId, Action<HarmonyUser, UserManager<HarmonyUser>> change)
        {
            using var scope = services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
            var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException($"No user {userId}.");
            change(user, users);
            var result = await users.UpdateAsync(user);
            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        /// <summary>Stores a hash of <paramref name="password"/>, as an account created before the password policy has.</summary>
        internal static Task SetPasswordHashAsync(IServiceProvider services, string userId, string password) =>
            UpdateUserAsync(services, userId, (account, users) => account.PasswordHash = users.PasswordHasher.HashPassword(account, password));

        /// <summary>The account as the database holds it now.</summary>
        internal static async Task<HarmonyUser> ReadUserAsync(IServiceProvider services, string userId)
        {
            using var scope = services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Users.AsNoTracking().SingleAsync(user => user.Id == userId, TestContext.Current.CancellationToken);
        }
    }

    internal static class SignInAnswers
    {
        /// <summary>The status code and the raw body of a sign-in.</summary>
        public static async Task<(int Status, string Body)> SignInRawAsync(this HttpClient client, string email, string password)
        {
            using var response = await client.PostSignInAsync(email, password);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        /// <summary>Signs in and checks the answer is the generic sign-in failure (FR-335).</summary>
        public static async Task ShouldFailGenericallyAsync(this HttpClient client, string email, string password)
        {
            using var response = await client.PostSignInAsync(email, password);
            ((int)response.StatusCode).ShouldBe(200);
            var result = await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([SignInTests.GenericFailure]);
        }
    }
}
