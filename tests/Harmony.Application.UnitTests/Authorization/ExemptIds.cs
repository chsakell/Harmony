namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// ID members that a declared request leaves out on purpose, each with its reason (plan #27, <i>Per-request
    /// declarations</i>, column "Not declared"). <see cref="RequestDeclarationTests.EveryIdProperty_IsDeclaredOrExempt"/>
    /// accepts nothing else. Add an entry only with a reason a reviewer can check.
    /// </summary>
    internal static class ExemptIds
    {
        /// <summary>Member names that are never a workspace, board or board item, on any request.</summary>
        public static readonly IReadOnlyDictionary<string, string> Everywhere = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["UserId"] = "a user, not a resource",
            ["UpdateId"] = "a SignalR correlation ID chosen by the client, not a resource",
        };

        /// <summary>One request type's members, by the path that violations name (for example <c>IssueType.Id</c>).</summary>
        public static readonly IReadOnlyDictionary<(Type Type, string Member), string> PerRequest =
            new Dictionary<(Type Type, string Member), string>();
    }
}
