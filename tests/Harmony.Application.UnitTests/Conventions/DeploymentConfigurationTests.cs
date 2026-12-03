using System.Net;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Conventions
{
    /// <summary>
    /// Compose and Kubernetes run the Api as Production, with a required signing key, an optional first administrator
    /// and a narrow <c>TrustedProxies</c> (spec #44, FR-350, FR-351). These read the committed files, because running
    /// them needs Docker or a cluster; the engineer runs them by hand (plan, Proof).
    /// </summary>
    public partial class DeploymentConfigurationTests
    {
        [Fact]
        [Trait("Requirement", "FR-350")]
        public void Compose_Api_RunsAsProductionWithRequiredKeyAndOptionalAdministrator()
        {
            var api = ComposeService("api");

            Setting(api, "ASPNETCORE_ENVIRONMENT").ShouldBe("Production");
            Setting(api, "IdentityConfiguration__SigningKey").ShouldStartWith("${HARMONY_JWT_SIGNING_KEY:?");
            Setting(api, "InitialAdministrator__Email").ShouldBe("${HARMONY_ADMIN_EMAIL:-}");
            Setting(api, "InitialAdministrator__Password").ShouldBe("${HARMONY_ADMIN_PASSWORD:-}");
        }

        /// <summary>
        /// The Api believes <c>X-Forwarded-For</c> only from the gateway's own address. Trusting the whole network
        /// would trust the network's Docker gateway too, which is where host and Docker Desktop callers come from.
        /// </summary>
        [Fact]
        [Trait("Requirement", "FR-350")]
        public void Compose_Api_TrustsOnlyTheGatewaysFixedAddress()
        {
            var trusted = Setting(ComposeService("api"), "IdentityConfiguration__TrustedProxies__0");
            var gateway = Match(GatewayAddress(), ComposeService("api_gateway"), "api_gateway must have a fixed ipv4_address on the default network");

            trusted.ShouldBe(gateway, "TrustedProxies__0 must be the gateway's ipv4_address, with the same variable and default");
            IPAddress.TryParse(Default(trusted), out _).ShouldBeTrue($"{trusted} must default to a single address, not a network");
        }

        /// <summary>Other containers take their addresses from <c>ip_range</c>, so none can take the gateway's.</summary>
        [Fact]
        [Trait("Requirement", "FR-350")]
        public void Compose_GatewayAddress_IsInTheSubnetAndOutsideTheDynamicRange()
        {
            var compose = Compose();
            var subnet = IPNetwork.Parse(Default(Match(Subnet(), compose, "the default network must set an ipam subnet")));
            var range = IPNetwork.Parse(Default(Match(IpRange(), compose, "the default network must set an ipam ip_range")));
            var gateway = IPAddress.Parse(Default(Match(GatewayAddress(), ComposeService("api_gateway"), "api_gateway must have an ipv4_address")));

            subnet.Contains(gateway).ShouldBeTrue($"{gateway} must be inside {subnet}");
            range.Contains(gateway).ShouldBeFalse($"{gateway} must be outside the dynamic range {range}");
        }

        [Fact]
        [Trait("Requirement", "FR-351")]
        public void Kubernetes_Api_RunsAsProductionWithRequiredKeyAndOptionalAdministrator()
        {
            var api = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".k8s", "base", "apps", "api.yaml"));

            EnvEntry(api, "ASPNETCORE_ENVIRONMENT").ShouldBe("value: Production");
            EnvEntry(api, "IdentityConfiguration__SigningKey").ShouldBe("secretKeyRef: { name: harmony-secrets, key: jwt-signing-key }");
            EnvEntry(api, "InitialAdministrator__Email").ShouldBe("secretKeyRef: { name: harmony-secrets, key: admin-email, optional: true }");
            EnvEntry(api, "InitialAdministrator__Password").ShouldBe("secretKeyRef: { name: harmony-secrets, key: admin-password, optional: true }");

            var trusted = EnvEntry(api, "IdentityConfiguration__TrustedProxies__0");
            trusted.ShouldStartWith("value: ");
            IPNetwork.TryParse(trusted["value: ".Length..].Trim('"'), out _).ShouldBeTrue($"{trusted} must be a CIDR network");
        }

        [Fact]
        [Trait("Requirement", "FR-351")]
        public void Kubernetes_CommittedSecrets_HaveNoSigningKey()
        {
            var secrets = Directory.GetFiles(Path.Combine(RepositoryRoot(), ".k8s"), "secrets.env", SearchOption.AllDirectories);

            secrets.ShouldNotBeEmpty();
            secrets.Where(path => File.ReadAllLines(path).Any(line => line.TrimStart().StartsWith("jwt-signing-key", StringComparison.Ordinal)))
                .ShouldBeEmpty("jwt-signing-key must be added to harmony-secrets by the operator, not committed");
        }

        /// <summary>The reading rule the Compose checks above rely on.</summary>
        [Fact]
        [Trait("Requirement", "FR-350")]
        public void Default_Reference_IsItsDefaultAndLiteralIsItself()
        {
            Default("${HARMONY_SUBNET:-172.30.0.0/24}").ShouldBe("172.30.0.0/24");
            Default("10.1.0.0/16").ShouldBe("10.1.0.0/16");
        }

        private static string Compose() => File.ReadAllText(Path.Combine(RepositoryRoot(), "docker-compose.yml"));

        /// <summary>A top-level service's lines, from <c>  name:</c> to the next line at its indent or less.</summary>
        private static string ComposeService(string name)
        {
            var lines = Compose().Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            var start = lines.IndexOf($"  {name}:");
            start.ShouldBeGreaterThanOrEqualTo(0, $"docker-compose.yml must define the {name} service");

            var end = lines.FindIndex(start + 1, line => line.Length > 0 && !line.StartsWith("   ", StringComparison.Ordinal) && !line.TrimStart().StartsWith('#'));
            return string.Join('\n', lines.Skip(start).Take((end < 0 ? lines.Count : end) - start));
        }

        private static string Setting(string service, string name)
        {
            var match = Regex.Match(service, $@"^\s+{Regex.Escape(name)}:[ \t]*(?<value>.*?)[ \t]*$", RegexOptions.Multiline);
            match.Success.ShouldBeTrue($"the service must set {name}");
            return match.Groups["value"].Value;
        }

        /// <summary>The line after <c>- name: &lt;name&gt;</c> in a Kubernetes env list, or after its <c>valueFrom:</c>.</summary>
        private static string EnvEntry(string[] lines, string name)
        {
            var index = Array.FindIndex(lines, line => line.Trim() == $"- name: {name}");
            index.ShouldBeGreaterThanOrEqualTo(0, $"api.yaml must set {name}");
            var next = lines[index + 1].Trim();
            return next == "valueFrom:" ? lines[index + 2].Trim() : next;
        }

        private static string Match(Regex pattern, string text, string because)
        {
            var match = pattern.Match(text);
            match.Success.ShouldBeTrue(because);
            return match.Groups["value"].Value;
        }

        /// <summary>The default of a Compose <c>${NAME:-default}</c> reference, or the value itself.</summary>
        private static string Default(string value)
        {
            var reference = Regex.Match(value, @"^\$\{\w+:-(?<default>[^}]*)\}$");
            return reference.Success ? reference.Groups["default"].Value : value;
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

        [GeneratedRegex(@"^\s+ipv4_address:\s*(?<value>\S+)\s*$", RegexOptions.Multiline)]
        private static partial Regex GatewayAddress();

        [GeneratedRegex(@"^\s+-\s*subnet:\s*(?<value>\S+)\s*$", RegexOptions.Multiline)]
        private static partial Regex Subnet();

        [GeneratedRegex(@"^\s+ip_range:\s*(?<value>\S+)\s*$", RegexOptions.Multiline)]
        private static partial Regex IpRange();
    }
}
