using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Configurations;
using Harmony.Infrastructure.Services.Identity.Options;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.UnitTests.Identity
{
    /// <summary>
    /// The startup checks of <c>IdentityConfiguration</c> (spec #44, configuration contract). Every failure names the
    /// setting and never contains its value.
    /// </summary>
    public class IdentityConfigurationValidatorTests
    {
        /// <summary>
        /// The key that was committed in appsettings.json until #44, and so is public. It is needed here only to prove
        /// that the Api refuses it (FR-352); production code knows it only by its SHA-256 hash (NFR-301). The value
        /// lives once, in the Api tests' <c>Published.cs</c>, linked into this project.
        /// </summary>
        private const string PublishedKey = Published.SigningKey;

        private const string ValidKey = "a-test-key-that-is-long-enough-for-hs256-0123456789";

        [Theory]
        [Trait("Requirement", "FR-301")]
        [InlineData(null)]
        [InlineData("")]
        public void Validate_KeyMissingOutsideDevelopment_FailsNamingSetting(string? key)
        {
            var result = Validate(Environments.Production, new IdentityConfiguration { SigningKey = key });

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain("IdentityConfiguration:SigningKey");
        }

        [Theory]
        [Trait("Requirement", "FR-301")]
        [Trait("Requirement", "FR-303")]
        [InlineData(null)]
        [InlineData("")]
        public void Validate_KeyMissingInDevelopment_Succeeds(string? key)
        {
            Validate(Environments.Development, new IdentityConfiguration { SigningKey = key }).Succeeded.ShouldBeTrue();
        }

        [Theory]
        [Trait("Requirement", "FR-302")]
        [InlineData("Development")]
        [InlineData("Production")]
        public void Validate_Key31Bytes_FailsNaming32ByteMinimum(string environment)
        {
            var key = new string('k', 31);

            var result = Validate(environment, new IdentityConfiguration { SigningKey = key });

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain("IdentityConfiguration:SigningKey");
            result.FailureMessage.ShouldContain("32 bytes");
            result.FailureMessage.ShouldNotContain(key);
        }

        /// <summary>Length is counted in UTF-8 bytes: 16 two-byte characters are 32 bytes.</summary>
        [Fact]
        [Trait("Requirement", "FR-302")]
        public void Validate_Key32BytesOfTwoByteCharacters_Succeeds()
        {
            Validate(Environments.Production, new IdentityConfiguration { SigningKey = new string('é', 16) })
                .Succeeded.ShouldBeTrue();
        }

        [Theory]
        [Trait("Requirement", "FR-352")]
        [Trait("Requirement", "NFR-301")]
        [InlineData("Development")]
        [InlineData("Production")]
        public void Validate_PublishedKey_FailsSayingPublished(string environment)
        {
            var result = Validate(environment, new IdentityConfiguration { SigningKey = PublishedKey });

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain("IdentityConfiguration:SigningKey");
            result.FailureMessage.ShouldContain("published");
            result.FailureMessage.ShouldNotContain(PublishedKey);
        }

        [Theory]
        [Trait("Requirement", "FR-354")]
        [Trait("Requirement", "NFR-311")]
        [InlineData("AccessTokenMinutes", "4")]
        [InlineData("AccessTokenMinutes", "61")]
        [InlineData("SessionIdleDays", "0")]
        [InlineData("SessionIdleDays", "91")]
        [InlineData("SessionAbsoluteDays", "0")]
        [InlineData("SessionAbsoluteDays", "366")]
        [InlineData("MaxSessionsPerUser", "0")]
        [InlineData("MaxSessionsPerUser", "101")]
        [InlineData("LockoutAttempts", "2")]
        [InlineData("LockoutAttempts", "21")]
        [InlineData("LockoutMinutes", "0")]
        [InlineData("LockoutMinutes", "1441")]
        [InlineData("SignInRequestsPerMinute", "0")]
        [InlineData("SignInRequestsPerMinute", "10001")]
        [InlineData("SessionIdleDays", "40")]
        [InlineData("TrustedProxies", "10.0.0.0/33")]
        [InlineData("TrustedProxies", "not-an-address")]
        [InlineData("Issuer", "")]
        [InlineData("Audience", "")]
        public void Validate_NumberOutOfRange_FailsNamingSetting(string setting, string value)
        {
            var configuration = With(setting, value);

            var result = Validate(Environments.Production, configuration);

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain($"IdentityConfiguration:{setting}");
        }

        [Theory]
        [Trait("Requirement", "FR-354")]
        [Trait("Requirement", "NFR-311")]
        [InlineData("AccessTokenMinutes", "5")]
        [InlineData("AccessTokenMinutes", "60")]
        [InlineData("SessionIdleDays", "30")]
        [InlineData("SessionAbsoluteDays", "365")]
        [InlineData("MaxSessionsPerUser", "100")]
        [InlineData("LockoutAttempts", "3")]
        [InlineData("LockoutAttempts", "20")]
        [InlineData("LockoutMinutes", "1440")]
        [InlineData("SignInRequestsPerMinute", "10000")]
        [InlineData("TrustedProxies", "10.0.0.0/8")]
        [InlineData("TrustedProxies", "172.30.0.5")]
        [InlineData("TrustedProxies", "::1/128")]
        public void Validate_NumberInRange_Succeeds(string setting, string value)
        {
            var result = Validate(Environments.Production, With(setting, value));

            result.Succeeded.ShouldBeTrue(result.FailureMessage);
        }

        [Fact]
        [Trait("Requirement", "NFR-311")]
        public void Defaults_MatchConfigurationContract()
        {
            var configuration = new IdentityConfiguration();

            configuration.SigningKey.ShouldBeNull();
            configuration.Issuer.ShouldBe("harmony-api");
            configuration.Audience.ShouldBe("harmony");
            configuration.AccessTokenMinutes.ShouldBe(15);
            configuration.SessionIdleDays.ShouldBe(7);
            configuration.SessionAbsoluteDays.ShouldBe(30);
            configuration.MaxSessionsPerUser.ShouldBe(10);
            configuration.LockoutAttempts.ShouldBe(5);
            configuration.LockoutMinutes.ShouldBe(15);
            configuration.SignInRequestsPerMinute.ShouldBe(10);
            configuration.TrustedProxies.ShouldBeNull("the binder appends to an initialized array, so the default is applied later");
        }

        private static IdentityConfiguration With(string setting, string value)
        {
            var configuration = new IdentityConfiguration { SigningKey = ValidKey };
            switch (setting)
            {
                case "TrustedProxies":
                    configuration.TrustedProxies = ["127.0.0.0/8", value];
                    break;
                case "Issuer":
                    configuration.Issuer = value;
                    break;
                case "Audience":
                    configuration.Audience = value;
                    break;
                default:
                    typeof(IdentityConfiguration).GetProperty(setting)!.SetValue(configuration, int.Parse(value));
                    break;
            }

            return configuration;
        }

        private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(string environment, IdentityConfiguration configuration)
        {
            var hostEnvironment = Substitute.For<IHostEnvironment>();
            hostEnvironment.EnvironmentName.Returns(environment);
            return new IdentityConfigurationValidator(hostEnvironment).Validate(null, configuration);
        }
    }
}
