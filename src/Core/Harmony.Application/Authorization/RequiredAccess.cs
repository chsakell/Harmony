namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The access a request needs, as the matrix file's <c>access=</c> binding states it for the request's line.
    /// </summary>
    public enum RequiredAccess
    {
        Read,
        Change,
        BoardAdmin,
        WorkspaceMember,
        WorkspaceCreator
    }
}
