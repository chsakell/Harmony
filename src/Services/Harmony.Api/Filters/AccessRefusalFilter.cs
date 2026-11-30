using Harmony.Application.Exceptions;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Harmony.Api.Filters
{
    /// <summary>
    /// Turns a refusal of the authorization step into the result envelope of spec #27 NFR-205, with 404 for hidden and
    /// 403 for forbidden, and logs it once at Information level with no personal data (NFR-206).
    /// </summary>
    public sealed class AccessRefusalFilter(ILogger<AccessRefusalFilter> logger) : IAsyncExceptionFilter
    {
        public Task OnExceptionAsync(ExceptionContext context)
        {
            if (context.Exception is not AccessRefusedException refused)
            {
                return Task.CompletedTask;
            }

            var status = refused.Code == ResultCode.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status403Forbidden;

            logger.LogInformation(
                "Access refused with {Status}: user {UserId}, request {RequestType}, {ResourceKind} {ResourceId}, required access {RequiredAccess}",
                status, refused.UserId, refused.RequestType, refused.Kind, refused.ResourceId, refused.RequiredAccess);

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
    }
}
