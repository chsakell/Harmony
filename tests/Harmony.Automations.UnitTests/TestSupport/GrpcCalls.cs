using Grpc.Core;

namespace Harmony.Automations.UnitTests.TestSupport
{
    /// <summary>
    /// Builds the result of a generated gRPC client's async method, so a substituted client can answer without a
    /// network call.
    /// </summary>
    public static class GrpcCalls
    {
        public static AsyncUnaryCall<T> Answer<T>(T response) => new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }
}
