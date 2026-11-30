using System.Text;
using System.Text.Json.Nodes;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Shouldly;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// Runs one row of a role rule (spec #27, <i>Matrix rules</i>). The rule's user sends the line's request on a new
    /// fixture with the rule's visibility and memberships, on which they also wrote the comment, so the comment author
    /// rule (FR-227) never refuses an allowed row. A forbidden row also sends the owner's same request on another new
    /// fixture, which must not be refused (the owner wrote that fixture's comment), and proves that the refused request
    /// changed nothing: the fixture's stored state is the same, and nothing was published naming it (FR-214).
    /// </summary>
    public static class RoleRuleRunner
    {
        public static async Task RunAsync(ApiTestHost host, Rule rule, string method, string route)
        {
            var line = MatrixFile.Load().Lines.SingleOrDefault(line => line.Method == method && line.Route == route);
            if (MatrixRows.IsPlaceholder(method))
            {
                MatrixFile.Load().Lines.ShouldNotContain(line => line.Access != null && RowVerdict.Expect(rule, line.Access.Value) != null,
                    "the placeholder row stands in only while no line has an access this rule covers");
                return;
            }

            line.ShouldNotBeNull($"{method} {route} has no line in the matrix file");
            var expected = RowVerdict.Expect(rule, line.Access ?? throw new InvalidOperationException($"{method} {route} states no access="))
                ?? throw new InvalidOperationException($"{MatrixRows.DisplayName(rule, method, route)} is not a row of the rule");
            var ct = Xunit.TestContext.Current.CancellationToken;
            var api = await host.GetAsync();
            var user = UserFor(api, rule);
            var endpoint = api.Discovery().Actions.Single(action => action.Method == method && action.Route == route);
            var row = MatrixRows.DisplayName(rule, method, route);

            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, OptionsFor(api, rule, user));
            var before = expected == RoleExpectation.Forbidden ? await FixtureSnapshot.TakeAsync(api.Services, fixture, user.Id) : null;
            using var request = RequestBuilder.ForCaller(endpoint, line, fixture, user);
            var probe = expected == RoleExpectation.Forbidden ? await AddFileProbeAsync(request, line) : null;
            var response = await RowRunner.SendAsync(api, endpoint, request, api.Tokens.For(user), ct);

            if (expected == RoleExpectation.Allowed)
            {
                var allowed = RowVerdict.JudgeRole(expected, response, row);
                allowed.Passed.ShouldBeTrue(allowed.Message);
                return;
            }

            var after = await FixtureSnapshot.TakeAsync(api.Services, fixture, user.Id);
            var published = FixtureSnapshot.PublishedNaming(api.Publisher, fixture);

            var ownerFixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, OptionsFor(api, rule, user) with { CommentAuthorId = null });
            using var ownerRequest = RequestBuilder.ForCaller(endpoint, line, ownerFixture, api.Owner);
            var ownerProbe = await AddFileProbeAsync(ownerRequest, line);
            var owner = await RowRunner.SendAsync(api, endpoint, ownerRequest, api.Tokens.For(api.Owner), ct);

            var verdict = RowVerdict.JudgeRole(expected, response, row, owner);
            verdict.Passed.ShouldBeTrue(verdict.Message);
            after.ShouldBe(before, $"{row} was refused but changed the fixture's stored data (FR-214)");
            published.ShouldBeEmpty($"{row} was refused but published a message naming the fixture (FR-214)");
            if (probe is not null && ownerProbe is not null)
            {
                FileWritten(api, ownerProbe).ShouldBeTrue($"{row}: the owner's upload wrote no file, so the file check would prove nothing");
                FileWritten(api, probe).ShouldBeFalse($"{row} was refused but wrote a file under the Api's Files folder (FR-214)");
            }
        }

        /// <summary>
        /// For <c>POST api/Files</c>, gives the request's upload some bytes and a file name with an extension used by no
        /// other request, so that whether this request wrote a file can be told apart from parallel rows (FR-214). The
        /// Api names the stored file with a new GUID and keeps only the extension. Returns the extension, or null for other
        /// lines.
        /// </summary>
        private static async Task<string?> AddFileProbeAsync(HttpRequestMessage request, MatrixLine line)
        {
            if (line.Method != "POST" || line.Route != "api/Files" || request.Content is null)
            {
                return null;
            }

            var body = JsonNode.Parse(await request.Content.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken))!.AsObject();
            var extension = ".x" + Guid.NewGuid().ToString("N")[..8];
            body["Data"] = Convert.ToBase64String([0x48, 0x61, 0x72, 0x6d]);
            body["FileName"] = "matrix" + extension;
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            return extension;
        }

        private static bool FileWritten(ApiTestHost api, string extension) =>
            Directory.EnumerateFiles(Path.Combine(api.Folder, "Files"), "*" + extension, SearchOption.AllDirectories).Any();

        public static TestUser UserFor(ApiTestHost api, Rule rule) => rule switch
        {
            Rule.Observer => api.Observer,
            Rule.PublicReader => api.PublicReader,
            Rule.WorkspaceInsider or Rule.WorkspaceMember => api.WorkspaceInsider,
            Rule.BoardMember => api.BoardMember,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Only the role rules have a harness user."),
        };

        /// <summary>The rule's fixture (spec #27, <i>Matrix rules</i>): its visibility and the user's memberships.</summary>
        public static FixtureOptions OptionsFor(ApiTestHost api, Rule rule, TestUser user) => rule switch
        {
            Rule.Observer => new FixtureOptions(BoardMembers: [(user.Id, UserBoardAccess.Observer)], WorkspaceMembers: [user.Id], CommentAuthorId: user.Id),
            Rule.PublicReader => new FixtureOptions(Visibility: BoardVisibility.Public, CommentAuthorId: user.Id),
            Rule.WorkspaceInsider => new FixtureOptions(Visibility: BoardVisibility.Workspace, WorkspaceMembers: [user.Id], CommentAuthorId: user.Id),
            Rule.BoardMember => new FixtureOptions(BoardMembers: [(user.Id, UserBoardAccess.Member)], WorkspaceMembers: [user.Id], CommentAuthorId: user.Id),
            Rule.WorkspaceMember => new FixtureOptions(WorkspaceMembers: [user.Id], CommentAuthorId: user.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Only the role rules have role fixtures."),
        };
    }
}
