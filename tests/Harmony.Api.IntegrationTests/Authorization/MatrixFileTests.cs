using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The matrix file parser on in-memory text (plan, <i>Matrix file contract</i>). Pure code: no host.
    /// </summary>
    public class MatrixFileTests
    {
        private const string Header = "| Route | Method | Scope | Anonymous | Non-member | Non-admin | Bindings |";

        private static readonly string[] ValidLines =
        [
            "| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | - | access=read; id=board |",
            "| api/CheckLists/{id:guid}/title | PUT | resource | gap R-07 | refused | - | access=change; id=checklist; ListId=checklist |",
            "| api/identity/role/{id} | DELETE | administration | refused | - | refused | permission=Permissions.Roles.Delete |",
            "| api/identity/token | POST | public | - | - | - |  |",
        ];

        [Fact]
        [Trait("Requirement", "FR-042")]
        public void Parse_ValidFile_ReturnsLinesAndBaselines()
        {
            var document = MatrixFile.Parse(Document(ValidLines, anonymousGaps: 3, nonMemberGaps: 1));

            document.Baselines.ShouldBe(new Baselines(3, 1));
            document.Lines.Count.ShouldBe(4);
            var load = document.Lines[0];
            load.Route.ShouldBe("api/Board/{id:guid}/load");
            load.Method.ShouldBe("POST");
            load.Scope.ShouldBe(Scope.Resource);
            load.Anonymous.ShouldBe(Mark.KnownGap);
            load.NonMember.ShouldBe(Mark.KnownGap);
            load.Bindings.ShouldBe([new Binding("id", "board")]);
            load.FixedBody.ShouldBeNull();
            document.Lines[1].NonMember.ShouldBe(Mark.Refused);
            document.Lines[1].Bindings.ShouldBe([new Binding("id", "checklist"), new Binding("ListId", "checklist")]);
            document.Lines[2].NonMember.ShouldBe(Mark.NotApplicable);
            document.Lines[3].Anonymous.ShouldBe(Mark.NotApplicable);
        }

        [Fact]
        [Trait("Requirement", "FR-113")]
        public void Parse_AdministrationLine_ReadsPermissionOutsideBindings()
        {
            var document = MatrixFile.Parse(Document(ValidLines, anonymousGaps: 3, nonMemberGaps: 1));

            var role = document.Lines[2];
            role.Scope.ShouldBe(Scope.Administration);
            role.NonAdmin.ShouldBe(Mark.Refused);
            role.Permission.ShouldBe("Permissions.Roles.Delete");
            role.Bindings.ShouldBeEmpty();
            document.Lines[0].NonAdmin.ShouldBe(Mark.NotApplicable);
            document.Lines[0].Permission.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-260")]
        public void Parse_ResourceLine_ReadsAccessOutsideBindings()
        {
            var document = MatrixFile.Parse(Document(ValidLines, anonymousGaps: 3, nonMemberGaps: 1));

            document.Lines[0].Access.ShouldBe(RequiredAccess.Read);
            document.Lines[0].Bindings.ShouldBe([new Binding("id", "board")]);
            document.Lines[1].Access.ShouldBe(RequiredAccess.Change);
            document.Lines[1].Bindings.ShouldBe([new Binding("id", "checklist"), new Binding("ListId", "checklist")]);
            document.Lines[2].Access.ShouldBeNull();
            document.Lines[3].Access.ShouldBeNull();
        }

        [Theory]
        [Trait("Requirement", "FR-260")]
        [InlineData("read", RequiredAccess.Read)]
        [InlineData("change", RequiredAccess.Change)]
        [InlineData("board-admin", RequiredAccess.BoardAdmin)]
        [InlineData("workspace-member", RequiredAccess.WorkspaceMember)]
        [InlineData("workspace-creator", RequiredAccess.WorkspaceCreator)]
        public void Parse_EachAccessValue_IsRead(string text, RequiredAccess expected)
        {
            var line = $"| api/Board/{{id:guid}}/load | POST | resource | refused | refused | - | id=board; access={text} |";

            var document = MatrixFile.Parse(Document([line], 0, 0));

            document.Lines.ShouldHaveSingleItem().Access.ShouldBe(expected);
            document.Lines[0].Bindings.ShouldBe([new Binding("id", "board")]);
        }

        [Theory]
        [Trait("Requirement", "FR-260")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | refused | refused | - | id=board |")]
        [InlineData("| api/CheckLists | POST | resource | refused | refused | - |  |")]
        public void Parse_ResourceLineWithoutAccess_FailsNamingLine(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain($"line {FirstLineNumber} states no required access");
            exception.Message.ShouldContain("access=");
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-260")]
        public void Parse_UnknownAccess_FailsNamingLine()
        {
            var line = "| api/Board/{id:guid}/load | POST | resource | refused | refused | - | access=write; id=board |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain($"line {FirstLineNumber} states an unknown required access 'write'");
            exception.Message.ShouldContain("read, change, board-admin, workspace-member or workspace-creator");
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-260")]
        public void Parse_AccessTwice_FailsNamingLine()
        {
            var line = "| api/Board/{id:guid}/load | POST | resource | refused | refused | - | access=read; id=board; access=change |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain($"line {FirstLineNumber} states access= twice");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-260")]
        [InlineData("| api/identity/token | POST | public | - | - | - | access=read |")]
        [InlineData("| api/identity/account/UpdateProfile | PUT | self | refused | - | - | access=change |")]
        [InlineData("| api/identity/role/{id} | DELETE | administration | refused | - | refused | permission=Permissions.Roles.Delete; access=board-admin |")]
        public void Parse_AccessOnOtherScope_FailsNamingLine(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain($"line {FirstLineNumber} ");
            exception.Message.ShouldContain("only a resource endpoint states a required access");
            exception.Message.ShouldContain(line);
        }

        /// <summary>The checked-in file states the plan's required access on every resource line (plan, <i>Decisions</i>).</summary>
        [Fact]
        [Trait("Requirement", "FR-260")]
        [Trait("Requirement", "FR-624")]
        [Trait("Requirement", "NFR-606")]
        public void MatrixFile_Counts_PerRequiredAccess()
        {
            var resource = MatrixFile.Load().Lines.Where(line => line.Scope == Scope.Resource).ToList();

            resource.Count.ShouldBe(81);
            resource.ShouldAllBe(line => line.Access != null);
            resource.Count(line => line.Access == RequiredAccess.Read).ShouldBe(23);
            resource.Count(line => line.Access == RequiredAccess.Change).ShouldBe(44);
            resource.Count(line => line.Access == RequiredAccess.BoardAdmin).ShouldBe(3);
            resource.Count(line => line.Access == RequiredAccess.WorkspaceMember).ShouldBe(6);
            resource.Count(line => line.Access == RequiredAccess.WorkspaceCreator).ShouldBe(5);
        }

        /// <summary>An administration endpoint ships closed: no rule may carry a known gap on its line (FR-113).</summary>
        [Fact]
        [Trait("Requirement", "FR-113")]
        public void Parse_AdministrationLineWithKnownGap_FailsNamingLine()
        {
            var line = "| api/identity/role/{id} | DELETE | administration | gap R-07 | - | refused | permission=Permissions.Roles.Delete |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 1, 0)));

            exception.Message.ShouldContain("administration endpoint");
            exception.Message.ShouldContain("known gap");
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-113")]
        public void Parse_AdministrationLineWithoutPermission_FailsNamingLine()
        {
            var line = "| api/identity/role/{id} | DELETE | administration | refused | - | refused |  |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain("permission=");
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-113")]
        public void Parse_UnknownPermission_FailsNamingLine()
        {
            var line = "| api/identity/role/{id} | DELETE | administration | refused | - | refused | permission=Permissions.Roles.Remove |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain("unknown permission 'Permissions.Roles.Remove'");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-113")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | refused | refused | - | access=read; id=board; permission=Permissions.Roles.View |")]
        [InlineData("| api/identity/token | POST | public | - | - | - | permission=Permissions.Users.View |")]
        public void Parse_PermissionOnOtherScope_FailsNamingLine(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain("only an administration endpoint names a permission");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-113")]
        [InlineData("| api/identity/role/{id} | DELETE | administration | refused | - | gap R-07 | permission=Permissions.Roles.Delete |")]
        [InlineData("| api/identity/role/{id} | DELETE | administration | refused | - | gap R-08 | permission=Permissions.Roles.Delete |")]
        public void Parse_NonAdminKnownGap_FailsNamingLine(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain("Non-admin");
            exception.Message.ShouldContain("no known gap");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-113")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | refused | refused | refused | access=read; id=board |")]
        [InlineData("| api/identity/account/UpdateProfile | PUT | self | refused | - | refused |  |")]
        [InlineData("| api/identity/role/{id} | DELETE | administration | refused | - | - | permission=Permissions.Roles.Delete |")]
        public void Parse_NonAdminMarkOnOtherScope_FailsNamingLine(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain("Non-admin mark");
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-012")]
        public void Parse_FixedBodyAsLastBinding_KeepsJsonWithSemicolons()
        {
            var line = "| api/Board | POST | resource | gap R-07 | gap R-08 | - | access=read; WorkspaceId=workspace; body={\"Key\":\"MTRX\",\"Title\":\"a;b\"} |";

            var document = MatrixFile.Parse(Document([line], anonymousGaps: 1, nonMemberGaps: 1));

            document.Lines[0].Bindings.ShouldBe([new Binding("WorkspaceId", "workspace")]);
            document.Lines[0].FixedBody.ShouldBe("{\"Key\":\"MTRX\",\"Title\":\"a;b\"}");
        }

        [Fact]
        [Trait("Requirement", "FR-012")]
        public void Parse_LineMovedToEnd_FailsOnSortOrder()
        {
            string[] moved = [ValidLines[0], ValidLines[2], ValidLines[3], ValidLines[1]];

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document(moved, 3, 1)));

            exception.Message.ShouldContain("out of order");
            exception.Message.ShouldContain(ValidLines[1]);
        }

        [Fact]
        [Trait("Requirement", "FR-012")]
        public void Parse_DuplicateLine_Fails()
        {
            string[] duplicated = [ValidLines[0], ValidLines[0], ValidLines[1], ValidLines[2], ValidLines[3]];

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document(duplicated, 4, 2)));

            exception.Message.ShouldContain("duplicate");
            exception.Message.ShouldContain(ValidLines[0]);
        }

        [Fact]
        [Trait("Requirement", "FR-012")]
        public void Parse_UnknownScope_FailsNamingLine()
        {
            var line = "| api/Board/{id:guid}/load | POST | board | gap R-07 | gap R-08 | - | id=board |";

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 1, 1)));

            exception.Message.ShouldContain("unknown scope 'board'");
            exception.Message.ShouldContain(line);
            exception.Message.ShouldContain($"line {HeaderLineNumber + 2}");
        }

        [Theory]
        [Trait("Requirement", "FR-040")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-08 | gap R-08 | - | access=read; id=board |")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-07 | - | access=read; id=board |")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-24 | gap R-08 | - | access=read; id=board |")]
        public void Parse_GapMarkNamesWrongItem_Fails(string line)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 1, 1)));

            exception.Message.ShouldContain("must name");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-012")]
        [InlineData("| api/identity/account/UpdateProfile | PUT | self | refused | refused | - |  |", "Non-member")]
        [InlineData("| api/identity/account/UpdateProfile | PUT | self | refused | gap R-08 | - |  |", "Non-member")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | - | - | access=read; id=board |", "Non-member")]
        [InlineData("| api/identity/token | POST | public | refused | - | - |  |", "Anonymous")]
        [InlineData("| api/identity/user | GET | administration | - | - | refused | permission=Permissions.Users.View |", "Anonymous")]
        public void Parse_NonMemberMarkOnSelfScope_Fails(string line, string column)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 0, 0)));

            exception.Message.ShouldContain($"{column} mark");
            exception.Message.ShouldContain(line);
        }

        [Theory]
        [Trait("Requirement", "FR-012")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | access=read; id=board |", "7 cells")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | maybe | gap R-08 | - | access=read; id=board |", "unknown mark 'maybe'")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | - | access=read; id=team |", "unknown kind 'team'")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | - | access=read; id |", "name=kind")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | - | access=read; body={}; id=board |", "body=")]
        [InlineData("| api/Board/{id:guid}/load | POST | resource | gap R-07 | gap R-08 | - | access=read; body={ |", "JSON")]
        [InlineData("| api/Board/{id:guid}/load | post | resource | gap R-07 | gap R-08 | - | access=read; id=board |", "method")]
        public void Parse_MalformedLine_FailsNamingLine(string line, string expected)
        {
            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(Document([line], 1, 1)));

            exception.Message.ShouldContain(expected);
            exception.Message.ShouldContain(line);
        }

        [Fact]
        [Trait("Requirement", "FR-012")]
        public void Parse_WrongHeader_Fails()
        {
            var text = Document(ValidLines, 3, 1).Replace(Header, "| Route | Method | Scope | Anonymous | Non-member | Bindings |", StringComparison.Ordinal);

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(text));

            exception.Message.ShouldContain("header");
        }

        [Fact]
        [Trait("Requirement", "FR-042")]
        public void Parse_MissingBaseline_Fails()
        {
            var text = Document(ValidLines, 3, 1).Replace("- Non-member known gaps: 1", string.Empty, StringComparison.Ordinal);

            var exception = Should.Throw<MatrixFileException>(() => MatrixFile.Parse(text));

            exception.Message.ShouldContain("Non-member known gaps");
        }

        private const int HeaderLineNumber = 9;

        /// <summary>The first endpoint line: after the header and the separator.</summary>
        private const int FirstLineNumber = HeaderLineNumber + 2;

        /// <summary>A file in the contract's shape; the header is on line <see cref="HeaderLineNumber"/>.</summary>
        private static string Document(IEnumerable<string> lines, int anonymousGaps, int nonMemberGaps) =>
            string.Join('\n',
            [
                "# Authorization matrix",
                "",
                "## Baselines",
                "",
                $"- Anonymous known gaps: {anonymousGaps}",
                $"- Non-member known gaps: {nonMemberGaps}",
                "",
                "## Endpoints",
                Header,
                "|---|---|---|---|---|---|---|",
                .. lines,
                "",
            ]);
    }
}
