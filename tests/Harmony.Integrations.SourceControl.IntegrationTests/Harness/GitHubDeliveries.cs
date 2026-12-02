using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Harness
{
    /// <summary>
    /// Builds webhook deliveries the way GitHub sends them: a JSON body POSTed to <c>/github</c> with the event name in
    /// <c>X-GitHub-Event</c> and, when the webhook has a secret, <c>X-Hub-Signature-256: sha256=&lt;hex HMAC-SHA256 of
    /// the body&gt;</c> (https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries).
    /// </summary>
    public static class GitHubDeliveries
    {
        public const string Path = "/github";
        public const string SignatureHeader = "X-Hub-Signature-256";

        /// <summary>Each test uses its own repository, so deliveries of tests running in parallel never share a lock.</summary>
        /// <remarks>The webhook models read the id as an int (GitHubRepository.Id).</remarks>
        public static long NewRepositoryId() => Random.Shared.Next(1_000_000, int.MaxValue);

        public static string Sign(string secret, string body) =>
            "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

        /// <summary>A delivery with the given signature header value, or none when it is null.</summary>
        public static HttpRequestMessage Delivery(string eventName, string body, string? signature)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Path)
            {
                Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
            };

            request.Headers.Add("X-GitHub-Event", eventName);
            request.Headers.Add("X-GitHub-Delivery", Guid.NewGuid().ToString());

            if (signature is not null)
            {
                request.Headers.Add(SignatureHeader, signature);
            }

            return request;
        }

        public static HttpRequestMessage Signed(string secret, string eventName, string body) =>
            Delivery(eventName, body, Sign(secret, body));

        public static string Ping(long repositoryId) => JsonSerializer.Serialize(new
        {
            zen = "Keep it logically awesome.",
            hook_id = 1,
            repository = Repository(repositoryId),
            sender = Sender,
        });

        /// <summary>A push of one commit, <paramref name="commitId"/>, to <paramref name="branch"/>.</summary>
        public static string Push(long repositoryId, string branch, string commitId)
        {
            var commit = Commit(commitId);

            return JsonSerializer.Serialize(new
            {
                @ref = $"refs/heads/{branch}",
                created = false,
                deleted = false,
                forced = false,
                repository = Repository(repositoryId),
                sender = Sender,
                commits = new[] { commit },
                head_commit = commit,
            });
        }

        /// <summary>
        /// The push GitHub sends when a branch is deleted: no commits and <c>head_commit: null</c>. The branch itself
        /// is removed by the <c>delete</c> event that GitHub sends as well.
        /// </summary>
        public static string BranchDeletionPush(long repositoryId, string branch) => JsonSerializer.Serialize(new
        {
            @ref = $"refs/heads/{branch}",
            created = false,
            deleted = true,
            forced = false,
            repository = Repository(repositoryId),
            sender = Sender,
            commits = Array.Empty<object>(),
            head_commit = (object?)null,
        });

        /// <summary>The <c>create</c> event for a new branch.</summary>
        public static string BranchCreated(long repositoryId, string branch) => JsonSerializer.Serialize(new
        {
            @ref = branch,
            ref_type = "branch",
            master_branch = "main",
            repository = Repository(repositoryId),
            sender = Sender,
        });

        /// <summary>A <c>pull_request</c> event that opens pull request #7 from <paramref name="branch"/> into main.</summary>
        public static string PullRequestOpened(long repositoryId, string branch) => JsonSerializer.Serialize(new
        {
            action = "opened",
            number = 7,
            pull_request = new
            {
                id = 2_000_007L,
                html_url = "https://github.com/octo-org/harmony-test/pull/7",
                diff_url = "https://github.com/octo-org/harmony-test/pull/7.diff",
                number = 7,
                state = "open",
                title = "HAR-1 Add a test",
                created_at = "2026-12-02T10:00:00Z",
                updated_at = "2026-12-02T10:00:00Z",
                closed_at = (string?)null,
                merged_at = (string?)null,
                merge_commit_sha = (string?)null,
                assignee = (object?)null,
                assignees = Array.Empty<object>(),
                requested_reviewers = Array.Empty<object>(),
                head = new { label = $"octo-org:{branch}", @ref = branch, sha = "a1b2c3" },
                @base = new { label = "octo-org:main", @ref = "main", sha = "d4e5f6" },
            },
            repository = Repository(repositoryId),
            sender = Sender,
        });

        private static object Repository(long repositoryId) => new
        {
            id = repositoryId,
            name = "harmony-test",
            full_name = "octo-org/harmony-test",
            html_url = "https://github.com/octo-org/harmony-test",
        };

        private static object Sender => new
        {
            login = "octocat",
            avatar_url = "https://avatars.githubusercontent.com/u/583231",
            html_url = "https://github.com/octocat",
        };

        private static object Commit(string commitId) => new
        {
            id = commitId,
            message = "HAR-1 Add a test",
            timestamp = "2026-12-02T10:00:00+00:00",
            url = $"https://github.com/octo-org/harmony-test/commit/{commitId}",
            author = new { name = "Octo Cat", email = "octocat@example.com", username = "octocat" },
            added = Array.Empty<string>(),
            removed = Array.Empty<string>(),
            modified = new[] { "README.md" },
        };
    }
}
