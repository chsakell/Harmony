using System.Xml.Linq;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Conventions
{
    /// <summary>
    /// Harmony uses only packages with an OSI-approved licence, so a package that went commercial is removed, not
    /// pinned (spec #46). These read the project files and package lists under <c>src</c> and <c>tests</c>:
    /// <c>*.csproj</c>, <c>*.props</c> and <c>*.targets</c>, outside <c>bin</c> and <c>obj</c>. No build file lives
    /// elsewhere, and other checkouts under the repository root are not read.
    /// </summary>
    public class PackageReferenceTests
    {
        /// <summary>The packages spec #46 adds, with the version (NFR-402) and licence expression (NFR-401) it approves.</summary>
        private static readonly (string Id, string Version, string Licence)[] AddedPackages =
        [
            ("Riok.Mapperly", "4.3.1", "Apache-2.0"),
        ];

        /// <summary>
        /// The packages spec #46 adds that ship their licence as a file, not an expression, with the version it approves
        /// (NFR-402). The file must be the MIT licence (NFR-401, Flagged concern 4).
        /// </summary>
        private static readonly (string Id, string Version)[] AddedPackagesWithLicenceFile =
        [
            ("Mediator.Abstractions", "3.0.2"),
            ("Mediator.SourceGenerator", "3.0.2"),
        ];

        /// <summary>The MIT licence (opensource.org/license/mit) without its copyright line.</summary>
        private const string MitLicence = """
            MIT License

            Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
            documentation files (the "Software"), to deal in the Software without restriction, including without
            limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the
            Software, and to permit persons to whom the Software is furnished to do so, subject to the following
            conditions:

            The above copyright notice and this permission notice shall be included in all copies or substantial portions
            of the Software.

            THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
            TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
            THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
            CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
            DEALINGS IN THE SOFTWARE.
            """;

        /// <summary>The advisories of AutoMapper 14.0.0 that the test projects suppressed until it was removed.</summary>
        private static readonly string[] AutoMapperAdvisories =
        [
            "GHSA-rvv3-g6hj-g44x",
            "GHSA-6vhm-j9h7-f9gh",
            "GHSA-gpwp-5797-mjff",
        ];

        private static readonly string[] PackageItems = ["PackageReference", "PackageVersion", "GlobalPackageReference"];

        private static readonly string[] SkippedFolders = ["bin", "obj", ".git", "node_modules"];

        [Fact]
        [Trait("Requirement", "FR-402")]
        public void ProjectsAndPackageLists_ReferenceNoAutoMapper()
        {
            References("AutoMapper").ShouldBeEmpty("AutoMapper 15 and later are commercially licensed; map with Mapperly");
        }

        [Fact]
        [Trait("Requirement", "FR-420")]
        public void ProjectsAndPackageLists_ReferenceNoMediatR()
        {
            References("MediatR").ShouldBeEmpty("MediatR 13 and later are commercially licensed; dispatch with Mediator");
        }

        [Fact]
        [Trait("Requirement", "FR-403")]
        public void TestProps_SuppressNoAutoMapperAdvisory()
        {
            var suppressed = BuildFiles(Path.Combine(RepositoryRoot(), "tests"))
                .SelectMany(file => Items(file, "NuGetAuditSuppress")
                    .Where(item => AutoMapperAdvisories.Any(id => Include(item).Contains(id, StringComparison.OrdinalIgnoreCase)))
                    .Select(item => $"{Relative(file)}: {Include(item)}"))
                .ToList();

            suppressed.ShouldBeEmpty("AutoMapper is gone, so its advisories must be reported again, not suppressed");
        }

        [Fact]
        [Trait("Requirement", "NFR-402")]
        public void AddedPackages_PinnedToApprovedStableVersion()
        {
            foreach (var (id, version) in AddedPackages.Select(package => (package.Id, package.Version)).Concat(AddedPackagesWithLicenceFile))
            {
                var pins = BuildFiles(Path.Combine(RepositoryRoot(), "src"))
                    .Concat(BuildFiles(Path.Combine(RepositoryRoot(), "tests")))
                    .SelectMany(file => PackageItems
                        .SelectMany(name => Items(file, name))
                        .Where(item => Include(item).Equals(id, StringComparison.OrdinalIgnoreCase)
                            || Update(item).Equals(id, StringComparison.OrdinalIgnoreCase))
                        .SelectMany(item => new[] { item.Attribute("Version"), item.Attribute("VersionOverride") })
                        .Where(attribute => attribute is not null)
                        .Select(attribute => $"{Relative(file)}: {attribute!.Name.LocalName}={attribute.Value}"))
                    .ToList();

                pins.ShouldHaveSingleItem($"{id} is pinned once, in the central package list")
                    .ShouldEndWith($"Version={version}");
                version.ShouldNotContain('-', $"{id} is a stable release");
            }
        }

        [Fact]
        [Trait("Requirement", "NFR-401")]
        public void AddedPackages_DeclareApprovedOsiLicenceExpression()
        {
            foreach (var (id, version, licence) in AddedPackages)
            {
                var nuspec = Path.Combine(GlobalPackagesFolder(), id.ToLowerInvariant(), version, $"{id.ToLowerInvariant()}.nuspec");
                File.Exists(nuspec).ShouldBeTrue($"{nuspec} exists after restore");

                var element = XDocument.Load(nuspec).Descendants().Single(element => element.Name.LocalName == "license");

                element.ShouldSatisfyAllConditions(
                    () => ((string?)element.Attribute("type")).ShouldBe("expression"),
                    () => element.Value.ShouldBe(licence));
            }
        }

        /// <summary>
        /// A package whose nuspec names a licence file instead of an expression: the file is the MIT licence, apart from
        /// its copyright line and line breaks.
        /// </summary>
        [Fact]
        [Trait("Requirement", "NFR-401")]
        public void AddedPackagesWithLicenceFile_ShipMitLicence()
        {
            foreach (var (id, version) in AddedPackagesWithLicenceFile)
            {
                var folder = Path.Combine(GlobalPackagesFolder(), id.ToLowerInvariant(), version);
                var nuspec = Path.Combine(folder, $"{id.ToLowerInvariant()}.nuspec");
                File.Exists(nuspec).ShouldBeTrue($"{nuspec} exists after restore");

                var element = XDocument.Load(nuspec).Descendants().Single(element => element.Name.LocalName == "license");
                ((string?)element.Attribute("type")).ShouldBe("file", $"{id} names a licence file");

                var lines = File.ReadAllLines(Path.Combine(folder, element.Value))
                    .Where(line => !line.TrimStart().StartsWith("Copyright", StringComparison.OrdinalIgnoreCase));

                Words(string.Join(' ', lines)).ShouldBe(Words(MitLicence), $"{id}'s licence file is the MIT licence");
            }
        }

        /// <summary>The text as single-spaced words, so line breaks and indentation do not count.</summary>
        private static string Words(string text) =>
            string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>
        /// Every package item for <paramref name="package"/> or one of its sub-packages (such as
        /// <c>AutoMapper.Extensions.Microsoft.DependencyInjection</c>), as <c>file: item</c>.
        /// </summary>
        private static List<string> References(string package) =>
            BuildFiles(Path.Combine(RepositoryRoot(), "src"))
                .Concat(BuildFiles(Path.Combine(RepositoryRoot(), "tests")))
                .SelectMany(file => PackageItems
                    .SelectMany(name => Items(file, name))
                    .Where(item => IsPackage(Include(item), package) || IsPackage(Update(item), package))
                    .Select(item => $"{Relative(file)}: {item.Name.LocalName} {Include(item)}{Update(item)}"))
                .ToList();

        private static bool IsPackage(string id, string package) =>
            id.Equals(package, StringComparison.OrdinalIgnoreCase)
            || id.StartsWith(package + ".", StringComparison.OrdinalIgnoreCase);

        private static IEnumerable<string> BuildFiles(string root) =>
            Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                .Where(file => file.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
                .Where(file => !Path.GetRelativePath(root, file)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Any(segment => SkippedFolders.Contains(segment, StringComparer.OrdinalIgnoreCase)));

        private static IEnumerable<XElement> Items(string file, string name) =>
            XDocument.Load(file).Descendants().Where(element => element.Name.LocalName == name);

        private static string Include(XElement item) => (string?)item.Attribute("Include") ?? string.Empty;

        private static string Update(XElement item) => (string?)item.Attribute("Update") ?? string.Empty;

        private static string Relative(string file) => Path.GetRelativePath(RepositoryRoot(), file);

        /// <summary>NuGet's global packages folder: <c>NUGET_PACKAGES</c> (set in CI), or the user's default.</summary>
        private static string GlobalPackagesFolder() =>
            Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } folder
                ? folder
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Harmony.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Harmony.slnx not found above " + AppContext.BaseDirectory);
        }
    }
}
