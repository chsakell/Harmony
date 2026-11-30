using Google.Protobuf;
using Grpc.Core;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Api.Protos;
using Harmony.Application.Constants;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Internal calls keep today's behaviour until R-09 (spec #27, FR-215): Automations assigns a card through the gRPC
    /// <c>UserCardService.AddUserCard</c> with no login, sending the trusted-client header as it does today, and the
    /// user is added to the card and, when not yet a board member, to the board.
    /// </summary>
    public class InternalCallTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-215")]
        public async Task AddUserCard_GrpcWithoutLogin_AddsOutsiderToCardAndBoard()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var outsider = api.NonMember.Id;
            using var channel = api.CreateGrpcChannel();

            var response = await AddUserCardAsync(channel.CreateCallInvoker(), new AddUserCardRequest
            {
                BoardId = fixture.BoardId.ToString(),
                CardId = fixture.CardId.ToString(),
                UserId = outsider,
            });

            response.Success.ShouldBeTrue(response.Error);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.UserCards.AnyAsync(userCard => userCard.CardId == fixture.CardId && userCard.UserId == outsider,
                TestContext.Current.CancellationToken)).ShouldBeTrue("the outsider is a card member");
            (await context.UserBoards.AnyAsync(userBoard => userBoard.BoardId == fixture.BoardId && userBoard.UserId == outsider,
                TestContext.Current.CancellationToken)).ShouldBeTrue("the outsider is a board member");
        }

        /// <summary>A hand-built call over the Api's own message types, as <c>GrpcAnonymousTests</c> does.</summary>
        private static async Task<AddUserCardResponse> AddUserCardAsync(CallInvoker invoker, AddUserCardRequest request)
        {
            var method = new Method<AddUserCardRequest, AddUserCardResponse>(MethodType.Unary, "UserCardService", "AddUserCard",
                Marshallers.Create<AddUserCardRequest>(message => message.ToByteArray(), _ => throw new NotSupportedException()),
                Marshallers.Create(message => message.ToByteArray(), AddUserCardResponse.Parser.ParseFrom));
            var headers = new Metadata { { ServiceConstants.TrustedClientHeader, ServiceConstants.HarmonyAutomations } };

            using var call = invoker.AsyncUnaryCall(method, host: null,
                new CallOptions(headers, cancellationToken: TestContext.Current.CancellationToken), request);
            return await call.ResponseAsync;
        }
    }
}
