using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Only a comment's author edits or deletes it (spec #27, FR-227), and the author's edits are change requests, so
    /// an author who has become an Observer, or who has left a Private board, is refused by the step.
    /// </summary>
    public class CommentAuthorTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-227")]
        public async Task AdminEditsOrDeletesOthersComment_Returns403Unchanged()
        {
            var api = await host.GetAsync();
            var author = await TestUsers.CreateAsync(api.Services, "author");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                BoardMembers: [(author.Id, UserBoardAccess.Member)], WorkspaceMembers: [author.Id], CommentAuthorId: author.Id));
            var textBefore = await CommentTextAsync(api, fixture.CommentId);

            using var edit = await EditAsync(api, api.Owner, fixture);
            using var delete = await DeleteAsync(api, api.Owner, fixture);

            await ResponseBodies.ShouldBeForbiddenAsync(edit);
            await ResponseBodies.ShouldBeForbiddenAsync(delete);
            (await CommentTextAsync(api, fixture.CommentId)).ShouldBe(textBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-227")]
        [Trait("Requirement", "FR-220")]
        public async Task ObserverEditsOwnComment_Returns403()
        {
            var api = await host.GetAsync();
            var author = await TestUsers.CreateAsync(api.Services, "author");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                BoardMembers: [(author.Id, UserBoardAccess.Observer)], WorkspaceMembers: [author.Id], CommentAuthorId: author.Id));
            var textBefore = await CommentTextAsync(api, fixture.CommentId);

            using var edit = await EditAsync(api, author, fixture);

            await ResponseBodies.ShouldBeForbiddenAsync(edit);
            (await CommentTextAsync(api, fixture.CommentId)).ShouldBe(textBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-227")]
        [Trait("Requirement", "FR-202")]
        public async Task RemovedFromPrivateBoard_EditsOwnComment_Returns404()
        {
            var api = await host.GetAsync();
            var author = await TestUsers.CreateAsync(api.Services, "author");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                WorkspaceMembers: [author.Id], CommentAuthorId: author.Id));
            var textBefore = await CommentTextAsync(api, fixture.CommentId);

            using var edit = await EditAsync(api, author, fixture);

            await ResponseBodies.ShouldBeNotFoundAsync(edit);
            (await CommentTextAsync(api, fixture.CommentId)).ShouldBe(textBefore);
        }

        private static async Task<HttpResponseMessage> EditAsync(ApiTestHost api, TestUser caller, Fixture fixture)
        {
            using var client = api.CreateClient(api.Tokens.For(caller));
            return await client.PutAsJsonAsync($"api/Comments/{fixture.CommentId}",
                new { CommentId = fixture.CommentId, Text = "Edited by someone" }, TestContext.Current.CancellationToken);
        }

        private static async Task<HttpResponseMessage> DeleteAsync(ApiTestHost api, TestUser caller, Fixture fixture)
        {
            using var client = api.CreateClient(api.Tokens.For(caller));
            return await client.PostAsJsonAsync($"api/Comments/{fixture.CommentId}",
                new { CommentId = fixture.CommentId, CardId = fixture.CardId, BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);
        }

        /// <summary>The comment's text, or null when it no longer exists.</summary>
        private static async Task<string?> CommentTextAsync(ApiTestHost api, Guid commentId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Comments.IgnoreQueryFilters().Where(comment => comment.Id == commentId).Select(comment => comment.Text)
                .SingleOrDefaultAsync(TestContext.Current.CancellationToken);
        }
    }
}
