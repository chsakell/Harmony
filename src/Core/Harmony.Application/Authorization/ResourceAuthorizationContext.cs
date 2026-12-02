namespace Harmony.Application.Authorization
{
    /// <summary>
    /// Per-request state of the authorization step (scoped). It remembers that an outer request was authorized, so
    /// that requests its handler sends are not checked again, and what the step decided, so that a refusal from a
    /// handler can be logged with the same fields as one from the step (NFR-206).
    /// </summary>
    public sealed class ResourceAuthorizationContext
    {
        private int _authorizedDepth;

        /// <summary>True while the handler of an allowed, declared request runs.</summary>
        public bool IsInsideAuthorizedRequest => Volatile.Read(ref _authorizedDepth) > 0;

        /// <summary>The name of the last request type the step checked.</summary>
        public string RequestType { get; private set; }

        /// <summary>The required access of the last request the step checked.</summary>
        public RequiredAccess? RequiredAccess { get; private set; }

        /// <summary>The decision for the last request the step checked.</summary>
        public AccessDecision Decision { get; private set; }

        internal void Record(string requestType, RequiredAccess requiredAccess, AccessDecision decision)
        {
            RequestType = requestType;
            RequiredAccess = requiredAccess;
            Decision = decision;
        }

        /// <summary>Marks the handler of an allowed request as running until the result is disposed.</summary>
        internal IDisposable EnterAuthorizedRequest()
        {
            Interlocked.Increment(ref _authorizedDepth);
            return new Exit(this);
        }

        private sealed class Exit(ResourceAuthorizationContext context) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    Interlocked.Decrement(ref context._authorizedDepth);
                }
            }
        }
    }
}
