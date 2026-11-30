using Harmony.Application.Contracts.Services.Authorization;

namespace Harmony.Application.Authorization
{
    /// <summary>
    /// Checks a declared request in this order (ADR 2026-11-30, rules 1 to 4):
    /// <list type="number">
    /// <item>the primary resource names something, and the caller can see its board or is a member of its workspace;</item>
    /// <item>every same-board resource is on the owning board;</item>
    /// <item>the caller's access allows the required access;</item>
    /// <item>every visible-only resource is on a board the caller can see.</item>
    /// </list>
    /// Steps 1, 2 and 4 refuse as hidden and step 3 as forbidden. Only an allowed request gets its owning board written.
    /// A retrospective board's access comes from its parent board, but it stays the owning board (FR-209).
    /// </summary>
    public class ResourceAuthorizer(IResourceAccessService access) : IResourceAuthorizer
    {
        public async Task<AccessDecision> AuthorizeAsync(IResourceRequest request, string userId)
        {
            ArgumentNullException.ThrowIfNull(request);

            var declaration = new Declaration();
            request.Declare(declaration);
            var required = request.RequiredAccess;

            var primary = declaration.PrimaryResource
                ?? throw new InvalidOperationException($"{request.GetType().Name} declares no primary resource.");

            if (primary.IsOptional && primary.RecordedId is null)
            {
                return AccessDecision.Allowed(null, null, null);
            }

            if (primary.Kind == ResourceKind.Workspace)
            {
                if (declaration.SameBoardResources.Count > 0 || declaration.VisibleOnlyResources.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"{request.GetType().Name} names board items, but its primary resource is a workspace.");
                }

                return await AuthorizeWorkspaceAsync(request, primary, required, userId);
            }

            if (required is RequiredAccess.WorkspaceMember or RequiredAccess.WorkspaceCreator)
            {
                throw new InvalidOperationException(
                    $"{request.GetType().Name} requires {required}, but its primary resource is a {primary.Kind}.");
            }

            if (primary.Id is not { } primaryId || string.IsNullOrEmpty(userId))
            {
                return AccessDecision.Hidden(primary.Kind, primary.RecordedId);
            }

            var owningBoardId = await access.GetOwningBoardAsync(primary.Kind, primaryId);
            var level = owningBoardId is { } boardId ? await LevelAsync(boardId, userId) : AccessLevel.None;
            if (owningBoardId is null || level < AccessLevel.PublicReader)
            {
                return AccessDecision.Hidden(primary.Kind, primary.RecordedId);
            }

            foreach (var (kind, ids) in declaration.SameBoardResources)
            {
                var owners = await access.GetOwningBoardsAsync(kind, ids);
                foreach (var id in ids)
                {
                    if (!owners.TryGetValue(id, out var owner) || owner != owningBoardId)
                    {
                        return AccessDecision.Hidden(kind, id.ToString());
                    }
                }
            }

            if (!Allows(required, level))
            {
                return AccessDecision.Forbidden(primary.Kind, primary.RecordedId, owningBoardId);
            }

            foreach (var (kind, id) in declaration.VisibleOnlyResources)
            {
                var targetBoardId = await access.GetOwningBoardAsync(kind, id);
                if (targetBoardId is null || await LevelAsync(targetBoardId.Value, userId) < AccessLevel.PublicReader)
                {
                    return AccessDecision.Hidden(kind, id.ToString());
                }
            }

            foreach (var write in declaration.Writers)
            {
                write(owningBoardId.Value);
            }

            return AccessDecision.Allowed(primary.Kind, primary.RecordedId, owningBoardId, level);
        }

        private async Task<AccessDecision> AuthorizeWorkspaceAsync(IResourceRequest request, PrimaryDeclaration primary,
            RequiredAccess required, string userId)
        {
            if (required is not (RequiredAccess.WorkspaceMember or RequiredAccess.WorkspaceCreator))
            {
                throw new InvalidOperationException(
                    $"{request.GetType().Name} requires {required}, but its primary resource is a workspace.");
            }

            if (primary.Id is not { } workspaceId || string.IsNullOrEmpty(userId))
            {
                return AccessDecision.Hidden(primary.Kind, primary.RecordedId);
            }

            var facts = await access.GetWorkspaceAccessAsync(workspaceId, userId);
            if (facts is null || !(facts.IsMember || facts.IsCreator))
            {
                return AccessDecision.Hidden(primary.Kind, primary.RecordedId);
            }

            return required == RequiredAccess.WorkspaceCreator && !facts.IsCreator
                ? AccessDecision.Forbidden(primary.Kind, primary.RecordedId, null)
                : AccessDecision.Allowed(primary.Kind, primary.RecordedId, null);
        }

        /// <summary>The caller's access level on a board; for a retrospective board, on its parent board.</summary>
        private async Task<AccessLevel> LevelAsync(Guid boardId, string userId)
        {
            var facts = await access.GetBoardAccessAsync(boardId, userId);
            if (facts?.ParentBoardId is { } parentBoardId)
            {
                facts = await access.GetBoardAccessAsync(parentBoardId, userId);
            }

            return facts is null ? AccessLevel.None : AccessLevels.Decide(facts);
        }

        private static bool Allows(RequiredAccess required, AccessLevel level) => required switch
        {
            RequiredAccess.Read => level >= AccessLevel.PublicReader,
            RequiredAccess.Change => level >= AccessLevel.Member,
            RequiredAccess.BoardAdmin => level == AccessLevel.Admin,
            _ => throw new ArgumentOutOfRangeException(nameof(required), required, "Not a board access."),
        };

        /// <summary>The ID recorded for a declared string ID that does not parse as a GUID.</summary>
        private const string InvalidId = "<invalid>";

        private sealed record PrimaryDeclaration(ResourceKind Kind, Guid? Id, string RecordedId, bool IsOptional);

        /// <summary>Records what a request declares.</summary>
        private sealed class Declaration : IResourceDeclaration
        {
            public PrimaryDeclaration PrimaryResource { get; private set; }

            public List<(ResourceKind Kind, IReadOnlyCollection<Guid> Ids)> SameBoardResources { get; } = [];

            public List<(ResourceKind Kind, Guid Id)> VisibleOnlyResources { get; } = [];

            public List<Action<Guid>> Writers { get; } = [];

            public void Primary(ResourceKind kind, Guid id) => SetPrimary(new PrimaryDeclaration(kind, id, id.ToString(), false));

            // NFR-206: the recorded ID reaches the refusal log, so caller text that is not a GUID is never recorded.
            public void Primary(ResourceKind kind, string id) =>
                SetPrimary(Guid.TryParse(id, out var parsed)
                    ? new PrimaryDeclaration(kind, parsed, parsed.ToString(), false)
                    : new PrimaryDeclaration(kind, null, InvalidId, false));

            public void OptionalPrimary(ResourceKind kind, Guid? id) =>
                SetPrimary(new PrimaryDeclaration(kind, id, id?.ToString(), true));

            public void SameBoard(ResourceKind kind, Guid? id)
            {
                if (id is { } value)
                {
                    SameBoardResources.Add((kind, [value]));
                }
            }

            public void SameBoard(ResourceKind kind, IEnumerable<Guid> ids)
            {
                var list = ids?.Distinct().ToList();
                if (list is { Count: > 0 })
                {
                    SameBoardResources.Add((kind, list));
                }
            }

            public void VisibleOnly(ResourceKind kind, Guid? id)
            {
                if (id is { } value)
                {
                    VisibleOnlyResources.Add((kind, value));
                }
            }

            public void WritesOwningBoardTo(Action<Guid> write) => Writers.Add(write);

            private void SetPrimary(PrimaryDeclaration primary)
            {
                if (PrimaryResource is not null)
                {
                    throw new InvalidOperationException("A request declares exactly one primary resource.");
                }

                PrimaryResource = primary;
            }
        }
    }
}
