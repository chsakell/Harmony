using System.Net;
using Harmony.ApiGateway;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Harmony.ApiGateway.UnitTests
{
    /// <summary>The gateway tells the Api who called it (spec #44, FR-332).</summary>
    public class ForwardedForHandlerTests
    {
        [Fact]
        [Trait("Requirement", "FR-332")]
        public async Task Send_NoHeader_SetsRemoteAddress()
        {
            var downstream = await SendAsync("198.51.100.20", forwardedFor: null);

            downstream.ShouldBe(["198.51.100.20"]);
        }

        [Fact]
        [Trait("Requirement", "FR-332")]
        public async Task Send_ExistingHeader_Appends()
        {
            var downstream = await SendAsync("198.51.100.20", forwardedFor: "203.0.113.7");

            downstream.ShouldBe(["203.0.113.7, 198.51.100.20"]);
        }

        [Fact]
        [Trait("Requirement", "FR-332")]
        public async Task Send_MappedIPv4_AppendsIPv4()
        {
            var downstream = await SendAsync("::ffff:198.51.100.20", forwardedFor: null);

            downstream.ShouldBe(["198.51.100.20"]);
        }

        /// <summary>The <c>X-Forwarded-For</c> values the downstream request carries.</summary>
        private static async Task<string[]> SendAsync(string remoteAddress, string? forwardedFor)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
            var recorder = new RecordingHandler();
            var handler = new ForwardedForHandler(new HttpContextAccessor { HttpContext = context }) { InnerHandler = recorder };
            using var invoker = new HttpMessageInvoker(handler);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://harmony-api/api/identity/token");
            if (forwardedFor is not null)
            {
                request.Headers.Add("X-Forwarded-For", forwardedFor);
            }

            using var response = await invoker.SendAsync(request, TestContext.Current.CancellationToken);

            return recorder.ForwardedFor;
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public string[] ForwardedFor { get; private set; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                ForwardedFor = request.Headers.TryGetValues("X-Forwarded-For", out var values) ? values.ToArray() : [];
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
        }
    }
}
