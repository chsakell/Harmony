using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Conventions
{
    /// <summary>
    /// No committed settings file gives the JWT signing key a value (spec #44, FR-308, NFR-312). A host reads the key
    /// from its secret store: Aspire user secrets, Compose's <c>.env</c>, or Kubernetes' <c>harmony-secrets</c>. A
    /// reference such as <c>${HARMONY_JWT_SIGNING_KEY:?...}</c> or a <c>secretKeyRef</c> is not a value.
    /// </summary>
    [Trait("Requirement", "FR-308")]
    [Trait("Requirement", "NFR-312")]
    public partial class CommittedSecretsTests
    {
        /// <summary>The four names of the key in FR-308, as JSON paths, environment variables and secret keys.</summary>
        private const string KeyNames =
            @"IdentityConfiguration(?:__|:)SigningKey|AppConfiguration(?:__|:)Secret|HARMONY_JWT_SIGNING_KEY|jwt-signing-key";

        [Fact]
        public void RepositoryFiles_SetNoSigningKey()
        {
            var root = RepositoryRoot();
            var settings = Directory.GetFiles(Path.Combine(root, "src"), "appsettings*.json", SearchOption.AllDirectories)
                .Where(path => !IsBuildOutput(path))
                .ToList();
            var composeFiles = Directory.GetFiles(root, "docker-compose*.yml");
            var kubernetesFiles = Directory.GetFiles(Path.Combine(root, ".k8s"), "*", SearchOption.AllDirectories);
            var envExample = Path.Combine(root, ".env.example");

            settings.ShouldNotBeEmpty();
            composeFiles.Length.ShouldBeGreaterThanOrEqualTo(2);
            kubernetesFiles.ShouldNotBeEmpty();
            File.Exists(envExample).ShouldBeTrue();

            var violations = settings.SelectMany(path => JsonViolations(path, File.ReadAllText(path)))
                .Concat(composeFiles.Concat(kubernetesFiles).Append(envExample)
                    .SelectMany(path => TextViolations(path, File.ReadAllLines(path))))
                .Select(violation => Path.GetRelativePath(root, violation))
                .ToList();

            violations.ShouldBeEmpty("These files set the signing key; leave it empty and set it in the host's secret store: "
                + string.Join(", ", violations));
        }

        /// <summary>The line rule finds literal values and accepts empty values, references and secret references.</summary>
        [Fact]
        public void TextViolations_LiteralValues_AreFoundAndReferencesAreNot()
        {
            string[] lines =
            [
                "HARMONY_JWT_SIGNING_KEY=abc",
                "HARMONY_JWT_SIGNING_KEY=",
                "HARMONY_JWT_SIGNING_KEY=   # set me",
                "      IdentityConfiguration__SigningKey: literal-value",
                "      IdentityConfiguration__SigningKey: ${HARMONY_JWT_SIGNING_KEY:?Set HARMONY_JWT_SIGNING_KEY in .env}",
                "      AppConfiguration__Secret: \"quoted\"",
                "  - jwt-signing-key=from-a-generator",
                "            - name: IdentityConfiguration__SigningKey",
                "              value: \"inline\"",
                "            - name: IdentityConfiguration__SigningKey",
                "              valueFrom:",
                "                secretKeyRef: { name: harmony-secrets, key: jwt-signing-key }",
            ];

            TextViolations("file", lines).ShouldBe(["file:1", "file:4", "file:6", "file:7", "file:9"]);
        }

        [Fact]
        public void JsonViolations_SectionValue_IsFoundAndEmptyIsNot()
        {
            JsonViolations("a.json", """{ "IdentityConfiguration": { "SigningKey": "x" }, "AppConfiguration": { "Secret": "" } }""")
                .ShouldBe(["a.json:IdentityConfiguration:SigningKey"]);
            JsonViolations("b.json", """{ "AppConfiguration": { "Secret": "y" } }""")
                .ShouldBe(["b.json:AppConfiguration:Secret"]);
        }

        private static IEnumerable<string> JsonViolations(string path, string json)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });

            foreach (var (section, setting) in new[] { ("IdentityConfiguration", "SigningKey"), ("AppConfiguration", "Secret") })
            {
                var value = Property(document.RootElement, section) is { } sectionElement ? Property(sectionElement, setting) : null;
                if (value is { ValueKind: not JsonValueKind.Null } && !(value.Value.ValueKind == JsonValueKind.String && value.Value.GetString() == string.Empty))
                {
                    yield return $"{path}:{section}:{setting}";
                }
            }
        }

        /// <summary>Configuration keys are case-insensitive, so the property is too.</summary>
        private static JsonElement? Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object
                ? element.EnumerateObject().Where(property => property.NameEquals(name) || string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    .Select(property => (JsonElement?)property.Value).FirstOrDefault()
                : null;

        private static List<string> TextViolations(string path, IReadOnlyList<string> lines)
        {
            var violations = new List<string>();
            for (var index = 0; index < lines.Count; index++)
            {
                var assignment = Assignment().Match(lines[index]);
                if (assignment.Success && IsLiteral(assignment.Groups["value"].Value))
                {
                    violations.Add($"{path}:{index + 1}");
                    continue;
                }

                // A Kubernetes env list item: "- name: <key>" followed by "value: <literal>".
                if (EnvName().IsMatch(lines[index]) && index + 1 < lines.Count)
                {
                    var value = EnvValue().Match(lines[index + 1]);
                    if (value.Success && IsLiteral(value.Groups["value"].Value))
                    {
                        violations.Add($"{path}:{index + 2}");
                    }
                }
            }

            return violations;
        }

        /// <summary>A value that is not empty, a comment, or a <c>${...}</c> reference.</summary>
        private static bool IsLiteral(string value)
        {
            var trimmed = value.Trim();
            var comment = trimmed.IndexOf(" #", StringComparison.Ordinal);
            if (trimmed.StartsWith('#'))
            {
                return false;
            }

            if (comment >= 0)
            {
                trimmed = trimmed[..comment].Trim();
            }

            trimmed = trimmed.Trim('"', '\'', ',').Trim();
            return trimmed.Length > 0 && !trimmed.StartsWith("${", StringComparison.Ordinal);
        }

        private static bool IsBuildOutput(string path) =>
            path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj");

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Harmony.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Harmony.slnx not found above " + AppContext.BaseDirectory);
        }

        /// <summary><c>NAME=value</c> (env files, generator literals) or <c>NAME: value</c> (YAML), at the start of a line.</summary>
        [GeneratedRegex(@"^\s*(?:-\s*)?[""']?(?:" + KeyNames + @")[""']?\s*[:=](?<value>.*)$")]
        private static partial Regex Assignment();

        [GeneratedRegex(@"^\s*-\s*name:\s*[""']?(?:" + KeyNames + @")[""']?\s*$")]
        private static partial Regex EnvName();

        [GeneratedRegex(@"^\s*value:(?<value>.*)$")]
        private static partial Regex EnvValue();
    }
}
