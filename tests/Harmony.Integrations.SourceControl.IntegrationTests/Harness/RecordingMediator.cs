using System.Collections.Concurrent;
using Harmony.Shared.Wrapper;
using MediatR;
using NSubstitute;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Harness
{
    /// <summary>
    /// Stands in for MediatR in the SourceControl host. Every command the webhook sends is recorded when it arrives,
    /// then <see cref="OnSend"/> runs, so a test can hold a command (to see what other deliveries do meanwhile) or
    /// make it fail.
    /// </summary>
    public sealed class RecordingMediator
    {
        private readonly ConcurrentQueue<IBaseRequest> received = new();

        public RecordingMediator()
        {
            Mediator = Substitute.For<IMediator>();
            Mediator.Send(Arg.Any<IRequest<Result<bool>>>(), Arg.Any<CancellationToken>())
                .Returns(async call =>
                {
                    var command = call.Arg<IRequest<Result<bool>>>();
                    received.Enqueue(command);
                    await OnSend(command);
                    return Result<bool>.Success(true);
                });
        }

        public IMediator Mediator { get; }

        /// <summary>Runs after a command is recorded. By default it completes at once.</summary>
        public Func<IBaseRequest, Task> OnSend { get; set; } = _ => Task.CompletedTask;

        /// <summary>The commands received so far, in arrival order.</summary>
        public IReadOnlyList<IBaseRequest> Received => received.ToArray();
    }
}
