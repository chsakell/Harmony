using System.Collections;
using Harmony.Domain.Enums.SourceControl;
using Harmony.Domain.SourceControl;
using Shouldly;
using Xunit;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Mapping
{
    /// <summary>
    /// The pre-change output of the source-control mappings (spec #46). A branch is the only source mapped directly;
    /// the other four mappings are reached through its members. Every source member holds a distinct value and every
    /// destination member is asserted (FR-404), and a null source collection becomes an empty one (FR-405).
    /// Committed passing against AutoMapper before it was replaced.
    /// </summary>
    public class SourceControlMappingOutputTests
    {
        private static readonly DateTime Timestamp = new(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);

        private static readonly Dictionary<string, Func<object?>> CollectionCases = new()
        {
            ["Branch.Commits -> BranchDto.Commits"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.Commits = null)).Commits,
            ["Branch.PullRequests -> BranchDto.PullRequests"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.PullRequests = null)).PullRequests,
            ["Branch.Tags -> BranchDto.Tags"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.Tags = null)).Tags,
            ["Commit.Added -> CommitDto.Added"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.Commits[0].Added = null)).Commits[0].Added,
            ["Commit.Removed -> CommitDto.Removed"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.Commits[0].Removed = null)).Commits[0].Removed,
            ["Commit.Modified -> CommitDto.Modified"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.Commits[0].Modified = null)).Commits[0].Modified,
            ["PullRequest.Assignees -> PullRequestDto.Assignees"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.PullRequests[0].Assignees = null))
                    .PullRequests[0].Assignees,
            ["PullRequest.Reviewers -> PullRequestDto.Reviewers"] = () =>
                MapperUnderTest.ToBranchDto(With(Branch(), source => source.PullRequests[0].Reviewers = null))
                    .PullRequests[0].Reviewers,
        };

        public static readonly TheoryData<string> CollectionMembers = new(CollectionCases.Keys);

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_BranchToBranchDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToBranchDto(Branch());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe("branch-id"),
                () => dto.Name.ShouldBe("feature/46-mapper"),
                () => dto.Creator.Login.ShouldBe("creator"),
                () => dto.Commits.Select(commit => commit.Id).ShouldBe(["commit-1"]),
                () => dto.PullRequests.Select(pullRequest => pullRequest.Id).ShouldBe(["pr-1"]),
                () => dto.RepositoryUrl.ShouldBeNull(),
                () => dto.RepositoryName.ShouldBeNull(),
                () => dto.BranchUrl.ShouldBe("/tree/feature/46-mapper"),
                () => dto.CommitsUrl.ShouldBe("/commits/feature/46-mapper"),
                () => dto.Provider.ShouldBe(SourceControlProvider.GitHub),
                () => dto.Tags.ShouldBe(["v1.0", "v1.1"]));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_RepositoryUserToRepositoryUserDto_AllMembersMatchPreChangeOutput()
        {
            var creator = MapperUnderTest.ToBranchDto(Branch()).Creator;

            creator.ShouldSatisfyAllConditions(
                () => creator.Login.ShouldBe("creator"),
                () => creator.AvatarUrl.ShouldBe("https://avatars.example/creator"),
                () => creator.HtmlUrl.ShouldBe("https://github.example/creator"));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_CommitToCommitDto_AllMembersMatchPreChangeOutput()
        {
            var commit = MapperUnderTest.ToBranchDto(Branch()).Commits.ShouldHaveSingleItem();

            commit.ShouldSatisfyAllConditions(
                () => commit.Id.ShouldBe("commit-1"),
                () => commit.Message.ShouldBe("Add the mapper"),
                () => commit.Timestamp.ShouldBe(Timestamp),
                () => commit.Url.ShouldBe("https://github.example/commit-1"),
                () => commit.Author.Name.ShouldBe("Author Name"),
                () => commit.Added.ShouldBe(["added.cs"]),
                () => commit.Removed.ShouldBe(["removed.cs"]),
                () => commit.Modified.ShouldBe(["modified.cs"]));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_AuthorToAuthorDto_AllMembersMatchPreChangeOutput()
        {
            var author = MapperUnderTest.ToBranchDto(Branch()).Commits.ShouldHaveSingleItem().Author;

            author.ShouldSatisfyAllConditions(
                () => author.Name.ShouldBe("Author Name"),
                () => author.Email.ShouldBe("author@example.com"),
                () => author.Username.ShouldBe("author"));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_PullRequestToPullRequestDto_AllMembersMatchPreChangeOutput()
        {
            var pullRequest = MapperUnderTest.ToBranchDto(Branch()).PullRequests.ShouldHaveSingleItem();

            pullRequest.ShouldSatisfyAllConditions(
                () => pullRequest.Id.ShouldBe("pr-1"),
                () => pullRequest.HtmlUrl.ShouldBe("https://github.example/pull/7"),
                () => pullRequest.DiffUrl.ShouldBe("https://github.example/pull/7.diff"),
                () => pullRequest.State.ShouldBe(PullRequestState.Merged),
                () => pullRequest.Title.ShouldBe("Replace the mapper"),
                () => pullRequest.Number.ShouldBe(7),
                () => pullRequest.CreatedAt.ShouldBe(Timestamp.AddDays(1)),
                () => pullRequest.UpdatedAt.ShouldBe(Timestamp.AddDays(2)),
                () => pullRequest.ClosedAt.ShouldBe(Timestamp.AddDays(3)),
                () => pullRequest.MergedAt.ShouldBe(Timestamp.AddDays(4)),
                () => pullRequest.SourceBranch.ShouldBe("feature/46-mapper"),
                () => pullRequest.TargetBranch.ShouldBe("develop"),
                () => pullRequest.MergeCommitSha.ShouldBe("merge-sha"),
                () => pullRequest.Assignees.Select(user => user.Login).ShouldBe(["assignee"]),
                () => pullRequest.Reviewers.Select(user => user.Login).ShouldBe(["reviewer"]));
        }

        [Theory]
        [MemberData(nameof(CollectionMembers))]
        [Trait("Requirement", "FR-405")]
        public void Map_NullSourceCollection_DestinationEmpty(string collectionMember)
        {
            var destination = CollectionCases[collectionMember]();

            destination.ShouldBeAssignableTo<IEnumerable>().ShouldNotBeNull().Cast<object>().ShouldBeEmpty();
        }

        private static Branch Branch() => new()
        {
            Id = "branch-id",
            Name = "feature/46-mapper",
            RepositoryId = "repository-id",
            Creator = new RepositoryUser("creator", "https://avatars.example/creator", "https://github.example/creator"),
            Commits =
            [
                new Commit
                {
                    Id = "commit-1",
                    Message = "Add the mapper",
                    Timestamp = Timestamp,
                    Url = "https://github.example/commit-1",
                    Author = new Author { Name = "Author Name", Email = "author@example.com", Username = "author" },
                    Added = ["added.cs"],
                    Removed = ["removed.cs"],
                    Modified = ["modified.cs"],
                },
            ],
            PullRequests =
            [
                new PullRequest
                {
                    Id = "pr-1",
                    HtmlUrl = "https://github.example/pull/7",
                    DiffUrl = "https://github.example/pull/7.diff",
                    State = PullRequestState.Merged,
                    Title = "Replace the mapper",
                    Number = 7,
                    CreatedAt = Timestamp.AddDays(1),
                    UpdatedAt = Timestamp.AddDays(2),
                    ClosedAt = Timestamp.AddDays(3),
                    MergedAt = Timestamp.AddDays(4),
                    SourceBranch = "feature/46-mapper",
                    TargetBranch = "develop",
                    MergeCommitSha = "merge-sha",
                    Assignees = [new RepositoryUser("assignee", "a-avatar", "a-html")],
                    Reviewers = [new RepositoryUser("reviewer", "r-avatar", "r-html")],
                },
            ],
            Tags = ["v1.0", "v1.1"],
            HeadCommitId = "commit-1",
        };

        private static T With<T>(T source, Action<T> change)
        {
            change(source);
            return source;
        }
    }
}
