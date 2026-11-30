using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Exceptions;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ResultEnvelope = Harmony.Shared.Wrapper.IResult;

namespace Harmony.Api.Filters
{
    /// <summary>
    /// Gives refusals their status and logs them once (spec #27, NFR-205, NFR-206):
    /// <list type="bullet">
    /// <item>a refusal of the authorization step (<see cref="AccessRefusedException"/>) becomes the result envelope with
    /// 404 for hidden or 403 for forbidden;</item>
    /// <item>a failed result from a handler with <see cref="ResultCode.NotFound"/>, <see cref="ResultCode.UnauthorisedAccess"/>
    /// or <see cref="ResultCode.Conflict"/> keeps its body and gets 404, 403 or 409.</item>
    /// </list>
    /// Each 404 and 403 writes one entry at Information level with no personal data. Every other result is unchanged.
    /// </summary>
    public sealed class AccessRefusalFilter(
        ILogger<AccessRefusalFilter> logger,
        ResourceAuthorizationContext authorization,
        ICurrentUserService currentUser) : IAsyncExceptionFilter, IAsyncAlwaysRunResultFilter
    {
        private const string RefusalMessage =
            "Access refused with {Status}: user {UserId}, request {RequestType}, {ResourceKind} {ResourceId}, required access {RequiredAccess}";

        public Task OnExceptionAsync(ExceptionContext context)
        {
            if (context.Exception is not AccessRefusedException refused)
            {
                return Task.CompletedTask;
            }

            var status = refused.Code == ResultCode.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status403Forbidden;

            logger.LogInformation(RefusalMessage, status, refused.UserId, refused.RequestType, refused.Kind, refused.ResourceId,
                refused.RequiredAccess);

            context.Result = new ObjectResult(new Result
            {
                Succeeded = false,
                Code = refused.Code,
                Messages = [refused.Message],
            })
            {
                StatusCode = status,
            };
            context.ExceptionHandled = true;

            return Task.CompletedTask;
        }

        public Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
        {
            if (context.Result is ObjectResult { Value: ResultEnvelope { Succeeded: false } envelope } result
                && result.StatusCode is null or StatusCodes.Status200OK
                && StatusFor(envelope.Code) is { } status)
            {
                result.StatusCode = status;

                if (status != StatusCodes.Status409Conflict)
                {
                    LogHandlerRefusal(status);
                }
            }

            return next();
        }

        private static int? StatusFor(ResultCode code) => code switch
        {
            ResultCode.NotFound => StatusCodes.Status404NotFound,
            ResultCode.UnauthorisedAccess => StatusCodes.Status403Forbidden,
            ResultCode.Conflict => StatusCodes.Status409Conflict,
            _ => null,
        };

        /// <summary>
        /// A handler refusal (FR-224, FR-226, FR-227, the FR-213 defence) is logged with what the step recorded: the
        /// request type, the owning board (or the workspace) and the required access.
        /// </summary>
        private void LogHandlerRefusal(int status)
        {
            var decision = authorization.Decision;
            (ResourceKind? kind, string? id) = decision?.OwningBoardId is { } boardId
                ? (ResourceKind.Board, boardId.ToString())
                : (decision?.Kind, decision?.ResourceId);

            logger.LogInformation(RefusalMessage, status, currentUser.UserId, authorization.RequestType, kind, id,
                authorization.RequiredAccess);
        }
    }
}
