namespace Harmony.Application.Authorization
{
    /// <summary>
    /// A request that names a workspace, a board or board items, and so is checked by the authorization step before
    /// its handler runs. Implement the members explicitly, so that they are neither model-bound nor serialized.
    /// </summary>
    public interface IResourceRequest
    {
        /// <summary>
        /// The access the caller needs, as the request's matrix line states it.
        /// </summary>
        RequiredAccess RequiredAccess { get; }

        /// <summary>
        /// Declares the request's IDs and where the resolved owning board is written.
        /// </summary>
        void Declare(IResourceDeclaration declaration);
    }
}
