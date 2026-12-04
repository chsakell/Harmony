using System.Collections.Concurrent;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services;
using Mediator;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>The object a probe handler returns, compared by reference (FR-422).</summary>
    public sealed class ProbeResult;

    /// <summary>A scoped service that stands in for a request scope's database context (FR-428).</summary>
    public sealed class ProbeScopedService;

    /// <summary>What a probe handler saw when it ran.</summary>
    public sealed record ProbeRun(string Request, string? UserId, ProbeScopedService Scoped, CancellationToken Token);

    /// <summary>
    /// Records, in order, the authorization step's access checks (through the substituted authorizer) and the runs of
    /// the probe handler. One per probe dispatcher.
    /// </summary>
    public sealed class ProbeLog
    {
        private readonly ConcurrentQueue<string> events = new();
        private readonly ConcurrentQueue<ProbeRun> runs = new();

        /// <summary>"authorize:&lt;label&gt;" and "handle:&lt;label&gt;", in the order they happened.</summary>
        public IReadOnlyList<string> Events => [.. events];

        public IReadOnlyList<ProbeRun> Runs => [.. runs];

        public void Authorized(string label) => events.Enqueue("authorize:" + label);

        public void Handled(ProbeRun run)
        {
            events.Enqueue("handle:" + run.Request);
            runs.Enqueue(run);
        }
    }

    /// <summary>
    /// A declared request for one card (#27): the authorization step checks it before its handler runs. What the
    /// handler does is set on the request.
    /// </summary>
    public sealed class DeclaredProbe(string label, Guid cardId) : IRequest<ProbeResult>, IResourceRequest
    {
        public string Label { get; } = label;

        public Guid CardId { get; } = cardId;

        /// <summary>What the handler returns.</summary>
        public ProbeResult Result { get; init; } = new();

        /// <summary>When set, the handler throws this exception instead of returning.</summary>
        public Exception? Throws { get; init; }

        /// <summary>When set, the handler sends this request through the dispatcher before it returns (FR-427).</summary>
        public DeclaredProbe? Inner { get; init; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
    }

    /// <summary>Records each run with the scoped services it was given, then does what the request asks.</summary>
    public sealed class DeclaredProbeHandler(ProbeLog log, ICurrentUserService currentUser, ProbeScopedService scoped, ISender sender)
        : IRequestHandler<DeclaredProbe, ProbeResult>
    {
        public async ValueTask<ProbeResult> Handle(DeclaredProbe request, CancellationToken cancellationToken)
        {
            log.Handled(new ProbeRun(request.Label, currentUser.UserId, scoped, cancellationToken));

            if (request.Throws is not null)
            {
                throw request.Throws;
            }

            if (request.Inner is not null)
            {
                await sender.Send(request.Inner, cancellationToken);
            }

            return request.Result;
        }
    }
}
