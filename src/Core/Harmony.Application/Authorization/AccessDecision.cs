namespace Harmony.Application.Authorization
{
    /// <summary>The outcome of checking one request.</summary>
    public enum AccessOutcome
    {
        Allowed,

        /// <summary>404: the caller cannot see the item, or a declared ID names nothing or an item of another board.</summary>
        Hidden,

        /// <summary>403: the caller can see the item, but their access does not allow the request.</summary>
        Forbidden
    }

    /// <summary>
    /// The authorizer's answer for one request.
    /// </summary>
    /// <param name="Outcome">Allowed, hidden or forbidden.</param>
    /// <param name="Kind">The kind of the resource the decision is about: the refused ID, or the primary resource.</param>
    /// <param name="ResourceId">That resource's ID as declared, or <c>&lt;invalid&gt;</c> for a string ID that is not a GUID (NFR-206).</param>
    /// <param name="OwningBoardId">The resolved owning board, when the primary resource is a board or board item.</param>
    /// <param name="CallerLevel">
    /// The caller's access level on the owning board (for a retrospective board, on its parent), when the request is
    /// allowed on a board; handlers read it for rules such as FR-226.
    /// </param>
    public sealed record AccessDecision(AccessOutcome Outcome, ResourceKind? Kind, string ResourceId, Guid? OwningBoardId,
        AccessLevel? CallerLevel = null)
    {
        public static AccessDecision Allowed(ResourceKind? kind, string resourceId, Guid? owningBoardId,
            AccessLevel? callerLevel = null) =>
            new(AccessOutcome.Allowed, kind, resourceId, owningBoardId, callerLevel);

        public static AccessDecision Hidden(ResourceKind kind, string resourceId) =>
            new(AccessOutcome.Hidden, kind, resourceId, null);

        public static AccessDecision Forbidden(ResourceKind kind, string resourceId, Guid? owningBoardId) =>
            new(AccessOutcome.Forbidden, kind, resourceId, owningBoardId);
    }
}
