using Harmony.Application.Contracts.Services;
using Harmony.Application.Exceptions;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The authorization step (ADR 2026-11-30): before the handler of a declared request runs, it asks
    /// <see cref="IResourceAuthorizer"/> and throws <see cref="AccessRefusedException"/> on a refusal, so the handler
    /// never runs (FR-214). It skips undeclared requests, internal calls (FR-215), and requests sent from inside the
    /// handler of an allowed request.
    /// </summary>
    public class ResourceAuthorizationBehavior<TRequest, TResponse>(
        ICurrentUserService currentUser,
        IResourceAuthorizer authorizer,
        ResourceAuthorizationContext context,
        IStringLocalizer<AccessMessages> localizer) : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull, IMessage
    {
        public async ValueTask<TResponse> Handle(TRequest request, MessageHandlerDelegate<TRequest, TResponse> next, CancellationToken cancellationToken)
        {
            if (request is not IResourceRequest resourceRequest || currentUser.IsInternalCall || context.IsInsideAuthorizedRequest)
            {
                return await next(request, cancellationToken);
            }

            var requestType = request.GetType().Name;
            var decision = await authorizer.AuthorizeAsync(resourceRequest, currentUser.UserId);
            context.Record(requestType, resourceRequest.RequiredAccess, decision);

            if (decision.Outcome != AccessOutcome.Allowed)
            {
                var (code, message) = decision.Outcome == AccessOutcome.Hidden
                    ? (ResultCode.NotFound, localizer[AccessMessages.NotFound].Value)
                    : (ResultCode.UnauthorisedAccess, localizer[AccessMessages.Forbidden].Value);

                throw new AccessRefusedException(code, message, currentUser.UserId, requestType, decision.Kind,
                    decision.ResourceId, resourceRequest.RequiredAccess);
            }

            using (context.EnterAuthorizedRequest())
            {
                return await next(request, cancellationToken);
            }
        }
    }
}
