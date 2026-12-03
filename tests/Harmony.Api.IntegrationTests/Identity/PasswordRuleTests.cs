using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Features.Users.Commands.UpdatePassword;
using Harmony.Application.Requests.Identity;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.User;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// The password policy on registration, password change and reset (spec #44, FR-337, FR-338, FR-357). A refused
    /// password is a 200 with <c>Succeeded: false</c> and a message that says why.
    /// </summary>
    public class PasswordRuleTests(ApiTestHost host)
    {
        private const string RegisterPath = "api/identity/user";
        private const string ResetPath = "api/identity/user/reset-password";
        private const string ChangePath = "api/identity/account/ChangePassword";

        [Fact]
        [Trait("Requirement", "FR-337")]
        public async Task Register11Chars_RefusedNaming12_12LowercaseSucceeds_129Refused()
        {
            var api = await host.GetAsync();
            using var client = api.CreateClient();

            var fiveChars = await RegisterAsync(client, "abcde");
            fiveChars.Succeeded.ShouldBeFalse();
            fiveChars.Messages.ShouldBe([PasswordPolicy.TooShortMessage]);

            var elevenChars = await RegisterAsync(client, "abcdefghijk");
            elevenChars.Succeeded.ShouldBeFalse();
            elevenChars.Messages.ShouldHaveSingleItem().ShouldContain("12");

            var twelveLowercase = await RegisterAsync(client, "abcdefghijkl");
            twelveLowercase.Succeeded.ShouldBeTrue(string.Join("; ", twelveLowercase.Messages));

            var tooLong = await RegisterAsync(client, new string('a', 129));
            tooLong.Succeeded.ShouldBeFalse();
            tooLong.Messages.ShouldBe([PasswordPolicy.TooLongMessage]);
        }

        [Theory]
        [Trait("Requirement", "FR-338")]
        [InlineData("change")]
        [InlineData("reset")]
        public async Task ChangeOrResetToPublished_RefusedWithReason(string how)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, how);

            var result = how == "change"
                ? await ChangeAsync(api, user, UserConstants.DefaultPassword)
                : await ResetAsync(api, user, UserConstants.DefaultPassword);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldContain(PasswordPolicy.PublishedMessage);
        }

        [Theory]
        [Trait("Requirement", "FR-357")]
        [InlineData("email in upper case")]
        [InlineData("username")]
        public async Task ChangeToOwnEmailOrUserName_Refused(string kind)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "ownname");
            var password = kind == "username" ? user.UserName : user.Email.ToUpperInvariant();

            var result = await ChangeAsync(api, user, password);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([PasswordPolicy.AccountNameMessage]);
        }

        private static async Task<Result> RegisterAsync(HttpClient client, string password)
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            using var response = await client.PostAsJsonAsync(RegisterPath, new RegisterRequest
            {
                FirstName = "Password",
                LastName = "Rule",
                Email = $"register{suffix}@matrix.test",
                UserName = $"register{suffix}",
                Password = password,
                ConfirmPassword = password,
            }, TestContext.Current.CancellationToken);

            return await ReadAsync(response);
        }

        private static async Task<Result> ChangeAsync(ApiTestHost api, TestUser user, string newPassword)
        {
            using var signIn = api.CreateClient();
            var tokens = await signIn.SignInAsync(user);
            using var client = api.CreateClient(tokens.Token);
            using var response = await client.PutAsJsonAsync(ChangePath, new UpdatePasswordCommand
            {
                Password = user.Password,
                NewPassword = newPassword,
                ConfirmNewPassword = newPassword,
            }, TestContext.Current.CancellationToken);

            return await ReadAsync(response);
        }

        private static async Task<Result> ResetAsync(ApiTestHost api, TestUser user, string newPassword)
        {
            string token;
            using (var scope = api.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
                token = await users.GeneratePasswordResetTokenAsync((await users.FindByIdAsync(user.Id))!);
            }

            using var client = api.CreateClient();
            using var response = await client.PostAsJsonAsync(ResetPath, new ResetPasswordRequest
            {
                Email = user.Email,
                Password = newPassword,
                ConfirmPassword = newPassword,
                Token = token,
            }, TestContext.Current.CancellationToken);

            return await ReadAsync(response);
        }

        private static async Task<Result> ReadAsync(HttpResponseMessage response)
        {
            ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return (await response.Content.ReadFromJsonAsync<Result>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        }
    }
}
