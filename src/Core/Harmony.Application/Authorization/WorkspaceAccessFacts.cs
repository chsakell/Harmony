namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The stored facts that decide what a user may do on one workspace.
    /// </summary>
    /// <param name="WorkspaceId">The workspace.</param>
    /// <param name="IsCreator">Whether the user created the workspace.</param>
    /// <param name="IsMember">Whether the user has a membership row for the workspace.</param>
    public record WorkspaceAccessFacts(Guid WorkspaceId, bool IsCreator, bool IsMember);
}
