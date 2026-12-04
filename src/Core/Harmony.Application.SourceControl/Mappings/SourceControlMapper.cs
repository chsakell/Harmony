using Harmony.Application.SourceControl.DTO;
using Harmony.Domain.SourceControl;
using Riok.Mapperly.Abstractions;

namespace Harmony.Application.SourceControl.Mappings
{
    /// <summary>
    /// Maps a source-control branch, with its creator, commits and pull requests, to its DTO (Mapperly,
    /// source-generated). It keeps AutoMapper's output (spec #46, FR-404, FR-405): a null source collection becomes an
    /// empty one, through the null-safe list methods at the end, and every list is a new list. A destination member
    /// that nothing fills must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything else fails the build
    /// (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class SourceControlMapper
    {
        /// <summary>
        /// The repository members are left for the caller, which knows the branch's repository; the provider keeps
        /// its default.
        /// </summary>
        [MapperIgnoreTarget(nameof(BranchDto.RepositoryUrl))]
        [MapperIgnoreTarget(nameof(BranchDto.RepositoryName))]
        [MapperIgnoreTarget(nameof(BranchDto.Provider))]
        public static partial BranchDto ToBranchDto(Branch branch);

        private static partial RepositoryUserDto MapRepositoryUser(RepositoryUser user);

        private static partial CommitDto MapCommit(Commit commit);

        private static partial AuthorDto MapAuthor(Author author);

        private static partial PullRequestDto MapPullRequest(PullRequest pullRequest);

        // Null-safe list methods: Mapperly uses each one for its exact list type.

        private static List<CommitDto> MapCommits(List<Commit> commits) =>
            commits is null ? [] : [.. commits.Select(MapCommit)];

        private static List<PullRequestDto> MapPullRequests(List<PullRequest> pullRequests) =>
            pullRequests is null ? [] : [.. pullRequests.Select(MapPullRequest)];

        private static List<RepositoryUserDto> MapRepositoryUsers(List<RepositoryUser> users) =>
            users is null ? [] : [.. users.Select(MapRepositoryUser)];

        private static List<string> CopyStrings(List<string> values) => values is null ? [] : [.. values];
    }
}
