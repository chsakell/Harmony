using System.Diagnostics;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// The repository's mapper settings make mapping mistakes build errors (spec #46). Each test builds the fixture in
    /// <c>tests/Fixtures/MapperSettings</c>, which imports only <c>src/Directory.Build.props</c>, into its own temporary
    /// folder and reads the build output. Each build takes several seconds.
    /// </summary>
    public class MapperSettingsTests
    {
        private static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(3);

        [Fact]
        [Trait("Requirement", "FR-408")]
        public void Build_UnmappedTargetMember_FailsWithRmg012NamingTypeAndMember()
        {
            var build = BuildFixture("UNMAPPED_TARGET");

            build.ExitCode.ShouldNotBe(0, build.Output);
            build.ErrorLines("RMG012").ShouldHaveSingleItem(build.Output)
                .ShouldSatisfyAllConditions(
                    line => line.ShouldContain("Unfilled"),
                    line => line.ShouldContain("Harmony.Fixtures.MapperSettings.FixtureTarget"));
        }

        [Fact]
        [Trait("Requirement", "FR-409")]
        public void Build_IgnoreOfMissingMember_FailsWithRmg004NamingMember()
        {
            var build = BuildFixture("IGNORE_MISSING");

            build.ExitCode.ShouldNotBe(0, build.Output);
            build.ErrorLines("RMG004").ShouldHaveSingleItem(build.Output).ShouldContain("Missing");
        }

        [Fact]
        [Trait("Requirement", "FR-408")]
        [Trait("Requirement", "FR-409")]
        public void Build_ValidMapper_Succeeds()
        {
            var build = BuildFixture(defineConstant: null);

            build.ShouldSatisfyAllConditions(
                () => build.ExitCode.ShouldBe(0, build.Output),
                () => build.Output.ShouldNotContain(": warning RMG", Case.Sensitive),
                () => build.Output.ShouldNotContain(": error RMG", Case.Sensitive));
        }

        private static FixtureBuild BuildFixture(string? defineConstant)
        {
            var project = Path.Combine(RepositoryRoot(), "tests", "Fixtures", "MapperSettings", "MapperSettings.csproj");
            var artifacts = Path.Combine(Path.GetTempPath(), "harmony-mapper-settings", Guid.NewGuid().ToString("N"));

            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in new[] { "build", project, "--no-incremental", "-nologo", "-nodeReuse:false", $"-p:FixtureArtifacts={artifacts}" })
            {
                start.ArgumentList.Add(argument);
            }

            if (defineConstant is not null)
            {
                start.ArgumentList.Add($"-p:DefineConstants={defineConstant}");
            }

            // A test host started by an IDE can carry that IDE's MSBuild settings; the child build uses the SDK's own.
            foreach (var name in start.Environment.Keys.Where(key => key.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                start.Environment.Remove(name);
            }

            try
            {
                using var process = Process.Start(start).ShouldNotBeNull();
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(BuildTimeout))
                {
                    process.Kill(entireProcessTree: true);
                    throw new TimeoutException($"Building the mapper-settings fixture took longer than {BuildTimeout}.");
                }

                return new FixtureBuild(process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
            }
            finally
            {
                if (Directory.Exists(artifacts))
                {
                    Directory.Delete(artifacts, recursive: true);
                }
            }
        }

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Harmony.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Harmony.slnx not found above " + AppContext.BaseDirectory);
        }

        private sealed record FixtureBuild(int ExitCode, string Output)
        {
            /// <summary>The distinct error lines for one diagnostic; MSBuild repeats each in its summary.</summary>
            public IReadOnlyList<string> ErrorLines(string diagnosticId) => Output
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.Contains($"error {diagnosticId}:", StringComparison.Ordinal))
                .Distinct()
                .ToList();
        }
    }
}
