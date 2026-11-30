namespace Harmony.Application.Authorization
{
    /// <summary>
    /// Receives the IDs a request declares. The primary resource decides the owning board or workspace; same-board
    /// resources must be on the owning board; a visible-only resource must be on a board the caller can see.
    /// </summary>
    public interface IResourceDeclaration
    {
        /// <summary>
        /// The resource that decides the owning board or workspace.
        /// </summary>
        void Primary(ResourceKind kind, Guid id);

        /// <summary>
        /// A primary resource carried as a string. A value that is not a GUID names nothing.
        /// </summary>
        void Primary(ResourceKind kind, string id);

        /// <summary>
        /// A primary resource that may be absent. When it is absent, nothing in the request is checked.
        /// </summary>
        void OptionalPrimary(ResourceKind kind, Guid? id);

        /// <summary>
        /// A resource that must be on the owning board. A null ID is ignored.
        /// </summary>
        void SameBoard(ResourceKind kind, Guid? id);

        /// <summary>
        /// Resources that must all be on the owning board. A null list is ignored.
        /// </summary>
        void SameBoard(ResourceKind kind, IEnumerable<Guid> ids);

        /// <summary>
        /// A resource on any board the caller can see. A null ID is ignored.
        /// </summary>
        void VisibleOnly(ResourceKind kind, Guid? id);

        /// <summary>
        /// Where the resolved owning board is written once the request is allowed.
        /// </summary>
        void WritesOwningBoardTo(Action<Guid> write);
    }
}
