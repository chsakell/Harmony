using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Conventions
{
    /// <summary>
    /// Under Aspire, the AppHost generates the Api's signing key on first run, keeps it in its user secrets as
    /// <c>Parameters:jwt-signing-key</c> and passes it to the Api (spec #44, FR-304). This reads AppHost.cs, because
    /// running the AppHost needs Docker and touches the user-secrets store; the engineer checks the stored value by
    /// hand (plan, Proof).
    /// </summary>
    [Trait("Requirement", "FR-304")]
    public partial class AppHostSigningKeyTests
    {
        [Fact]
        public void AppHost_DefinesPersistedJwtKeyOf64_PassedToApi()
        {
            var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Aspire", "Harmony.AppHost", "AppHost.cs"));

            var declaration = KeyDeclaration().Match(source);
            declaration.Success.ShouldBeTrue("AppHost.cs must declare: var <name> = builder.AddGeneratedSecret(\"jwt-signing-key\", minLength: <n>);");
            int.Parse(declaration.Groups["length"].Value).ShouldBeGreaterThanOrEqualTo(64);

            var generator = Generator().Match(source);
            generator.Success.ShouldBeTrue("AddGeneratedSecret must generate a persisted secret parameter of minLength characters");

            var api = ApiResource().Match(source);
            api.Success.ShouldBeTrue("AppHost.cs must declare the api resource");
            var passed = $@"\.WithEnvironment\(\s*""IdentityConfiguration__SigningKey""\s*,\s*{declaration.Groups["variable"].Value}\s*\)";
            Regex.IsMatch(api.Value, passed).ShouldBeTrue("the api resource must get IdentityConfiguration__SigningKey from the parameter");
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

        [GeneratedRegex(@"var\s+(?<variable>\w+)\s*=\s*builder\.AddGeneratedSecret\(\s*""jwt-signing-key""\s*,\s*minLength:\s*(?<length>\d+)\s*\)")]
        private static partial Regex KeyDeclaration();

        [GeneratedRegex(@"AddGeneratedSecret\(this IDistributedApplicationBuilder builder, string name, int minLength[^)]*\)\s*=>\s*builder\.AddParameter\(name, new GenerateParameterDefault \{ MinLength = minLength[^}]*\}, secret: true, persist: true\)")]
        private static partial Regex Generator();

        /// <summary>The api resource's declaration, up to the end of its statement.</summary>
        [GeneratedRegex(@"var\s+api\s*=\s*builder\.AddProject<Projects\.Harmony_Api>[^;]*;")]
        private static partial Regex ApiResource();
    }
}
