using System.Net;
using System.Text;
using System.Text.Json;
using Harmony.Client.Infrastructure.Managers.Project;
using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Managers
{
    /// <summary>What the sprint pages get back from a sprint action the Api refused (spec #56).</summary>
    public class SprintManagerTests
    {
        private const string OnlyIdleDeletes = "Only an Idle sprint can be deleted";

        [Fact]
        [Trait("Requirement", "FR-628")]
        public async Task DeleteSprint_Refused409_ReturnsApiMessage()
        {
            var sprintId = Guid.NewGuid();
            var body = JsonSerializer.Serialize(Result<bool>.Fail(OnlyIdleDeletes, ResultCode.Conflict),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var handler = new FixedResponse(HttpStatusCode.Conflict, body);
            using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://gateway.test/") };
            var manager = new SprintManager(httpClient);

            var result = await manager.DeleteSprint(sprintId);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([OnlyIdleDeletes]);
            handler.Request.ShouldNotBeNull().Method.ShouldBe(HttpMethod.Delete);
            handler.Request.RequestUri.ShouldNotBeNull().AbsolutePath.ShouldEndWith($"/api/sprints/{sprintId}", Case.Insensitive);
        }

        private sealed class FixedResponse(HttpStatusCode status, string body) : HttpMessageHandler
        {
            public HttpRequestMessage? Request { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Request = request;
                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                });
            }
        }
    }
}
