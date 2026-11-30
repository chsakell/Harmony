using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// A user who may only read a board sees what a board Member sees (spec #27): the Observer on a Private board
    /// (FR-222), a public reader on a Public board (FR-204) and a workspace member on a Workspace board (FR-205).
    /// </summary>
    public class RoleReadTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-204")]
        [Trait("Requirement", "FR-205")]
        [Trait("Requirement", "FR-222")]
        [InlineData("Observer", "load")]
        [InlineData("Observer", "card")]
        [InlineData("Public reader", "load")]
        [InlineData("Public reader", "card")]
        [InlineData("Workspace insider", "load")]
        [InlineData("Workspace insider", "card")]
        public async Task RoleRead_LoadAndGetCard_BodyEqualsBoardMembers(string role, string endpoint)
        {
            var api = await host.GetAsync();
            var reader = await TestUsers.CreateAsync(api.Services, "reader");
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var options = role switch
            {
                "Observer" => new FixtureOptions(BoardMembers: [(reader.Id, UserBoardAccess.Observer), (member.Id, UserBoardAccess.Member)],
                    WorkspaceMembers: [reader.Id, member.Id]),
                "Public reader" => new FixtureOptions(Visibility: BoardVisibility.Public, BoardMembers: [(member.Id, UserBoardAccess.Member)],
                    WorkspaceMembers: [member.Id]),
                _ => new FixtureOptions(Visibility: BoardVisibility.Workspace, BoardMembers: [(member.Id, UserBoardAccess.Member)],
                    WorkspaceMembers: [reader.Id, member.Id]),
            };
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, options);

            var memberBody = await ReadAsync(api, member, fixture, endpoint);
            var readerBody = await ReadAsync(api, reader, fixture, endpoint);

            readerBody.ShouldBe(memberBody, $"the {role} must see the {endpoint} body a board Member sees");
        }

        private static async Task<string> ReadAsync(ApiTestHost api, TestUser caller, Fixture fixture, string endpoint)
        {
            using var client = api.CreateClient(api.Tokens.For(caller));
            var ct = TestContext.Current.CancellationToken;
            // The lists are sent empty, as the client sends them: BoardService.LoadBoard reads ListIds without a null check.
            var load = new
            {
                BoardId = fixture.BoardId,
                MaxCardsPerList = 20,
                ListIds = Array.Empty<Guid>(),
                IssueTypeIds = Array.Empty<Guid>(),
                Assignees = Array.Empty<string>(),
            };
            using var response = endpoint == "load"
                ? await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/load", load, ct)
                : await client.GetAsync($"api/Cards/{fixture.CardId}", ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            text.ShouldContain("\"succeeded\":true", Case.Sensitive, text);
            return text;
        }
    }
}
