using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;

namespace Harmony.Application.Exceptions
{
    /// <summary>
    /// The authorization step refused a request before its handler ran. The Api turns it into a 404 or 403 result
    /// envelope and logs it once (spec #27, NFR-205, NFR-206).
    /// </summary>
    public class AccessRefusedException : Exception
    {
        public AccessRefusedException(ResultCode code, string message, string userId, string requestType,
            ResourceKind? kind, string resourceId, RequiredAccess requiredAccess)
            : base(message)
        {
            Code = code;
            UserId = userId;
            RequestType = requestType;
            Kind = kind;
            ResourceId = resourceId;
            RequiredAccess = requiredAccess;
        }

        /// <summary><see cref="ResultCode.NotFound"/> for hidden, <see cref="ResultCode.UnauthorisedAccess"/> for forbidden.</summary>
        public ResultCode Code { get; }

        public string UserId { get; }

        public string RequestType { get; }

        public ResourceKind? Kind { get; }

        public string ResourceId { get; }

        public RequiredAccess RequiredAccess { get; }
    }
}
