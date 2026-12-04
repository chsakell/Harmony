using System.Xml.Linq;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Conventions
{
    /// <summary>
    /// Harmony uses only packages with an OSI-approved licence, so a package that went commercial is removed, not
    /// pinned (spec #46). These read every committed project file and package list: <c>*.csproj</c>, <c>*.props</c> and
    /// <c>*.targets</c>, outside <c>bin</c> and <c>obj</c>.
    /// </summary>
    public class PackageReferenceTests
    {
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

        /// <summary>
        /// Every package item for <paramref name="package"/> or one of its sub-packages (such as
        /// <c>AutoMapper.Extensions.Microsoft.DependencyInjection</c>), as <c>file: item</c>.
        /// </summary>
        private static List<string> References(string package) =>
            BuildFiles(RepositoryRoot())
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
