using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Caching;
using Harmony.Application.DTO;
using Harmony.Application.DTO.Summaries;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Cards
{
    /// <summary>
    /// Creating or deleting a link updates the board's cached card summaries. A board whose summaries are not cached
    /// (expired, or after a restart) has no summaries to update, and the request still succeeds (#29).
    /// </summary>
    public class LinkCardSummaryTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Bug", "29")]
        public async Task CreateLink_CardSummariesNotCached_Returns200AndStoresLink()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await RemoveCachedSummariesAsync(api, fixture.BoardId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{fixture.CardId}/links",
                new { SourceCardId = fixture.CardId, TargetCardId = fixture.Card2Id, Type = LinkType.Blocks, BoardId = fixture.BoardId },
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var result = await response.Content.ReadFromJsonAsync<Result<LinkDetailsDto>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeTrue(text);
            (await LinkTypesAsync(api, fixture.CardId, fixture.Card2Id)).ShouldContain(LinkType.Blocks);
        }

        [Fact]
        [Trait("Bug", "29")]
        public async Task DeleteLink_CardSummariesNotCached_Returns200AndRemovesLink()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await RemoveCachedSummariesAsync(api, fixture.BoardId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.DeleteAsync($"api/Links/{fixture.LinkId}?boardId={fixture.BoardId}",
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var result = await response.Content.ReadFromJsonAsync<Result<List<Guid>>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeTrue(text);
            (await LinkTypesAsync(api, fixture.CardId, fixture.Card2Id)).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Bug", "29")]
        public async Task CreateLink_CardSummariesCached_CountsLinkOnBothCards()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using (var scope = api.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<ICardSummaryService>().SaveCardSummaries(fixture.BoardId,
                    new Dictionary<Guid, CardSummary>
                    {
                        [fixture.CardId] = new CardSummary { CardId = fixture.CardId },
                        [fixture.Card2Id] = new CardSummary { CardId = fixture.Card2Id },
                    });
            }
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{fixture.CardId}/links",
                new { SourceCardId = fixture.CardId, TargetCardId = fixture.Card2Id, Type = LinkType.Blocks, BoardId = fixture.BoardId },
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            using (var scope = api.Services.CreateScope())
            {
                var summaries = await scope.ServiceProvider.GetRequiredService<ICardSummaryService>().GetAllSummaries(fixture.BoardId);
                summaries[fixture.CardId].TotalLinks.ShouldBe(1);
                summaries[fixture.Card2Id].TotalLinks.ShouldBe(1);
            }
        }

        private static async Task RemoveCachedSummariesAsync(ApiTestHost api, Guid boardId)
        {
            using var scope = api.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ICacheService>()
                .RemoveAsync(CacheKeys.ActiveCardSummaries(boardId), TestContext.Current.CancellationToken);
        }

        private static async Task<List<LinkType>> LinkTypesAsync(ApiTestHost api, Guid sourceCardId, Guid targetCardId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Links
                .Where(link => link.SourceCardId == sourceCardId && link.TargetCardId == targetCardId)
                .Select(link => link.Type)
                .ToListAsync(TestContext.Current.CancellationToken);
        }
    }
}
