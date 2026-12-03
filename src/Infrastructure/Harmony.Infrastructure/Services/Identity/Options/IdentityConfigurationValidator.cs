using System.Net;
using System.Security.Cryptography;
using System.Text;
using Harmony.Application.Configurations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Services.Identity.Options
{
    /// <summary>
    /// Checks <see cref="IdentityConfiguration"/> against the configuration contract of spec #44 (FR-301, FR-302,
    /// FR-352, FR-354). Every failure names the setting and never contains a value.
    /// </summary>
    public sealed class IdentityConfigurationValidator(IHostEnvironment environment) : IValidateOptions<IdentityConfiguration>
    {
        /// <summary>The smallest signing key, in UTF-8 bytes: the HS256 hash size (RFC 7518, 3.2; NFR-301).</summary>
        public const int MinimumKeyBytes = 32;

        /// <summary>
        /// The upper-case hex SHA-256 of the UTF-8 bytes of the key that was committed in appsettings.json until #44.
        /// The value itself is not committed again (NFR-301).
        /// </summary>
        public const string PublishedSigningKeySha256 = "EE9EE26D490BDFAF0E9B3FC6921A53D34DCD4635B8991729CDD52DBEB5118105";

        private const string Section = IdentityConfiguration.SectionName;

        public ValidateOptionsResult Validate(string? name, IdentityConfiguration options)
        {
            var failures = new List<string>();

            ValidateSigningKey(options.SigningKey, failures);

            if (string.IsNullOrWhiteSpace(options.Issuer))
            {
                failures.Add($"{Section}:{nameof(options.Issuer)} must not be empty.");
            }

            if (string.IsNullOrWhiteSpace(options.Audience))
            {
                failures.Add($"{Section}:{nameof(options.Audience)} must not be empty.");
            }

            InRange(nameof(options.AccessTokenMinutes), options.AccessTokenMinutes, 5, 60, failures);
            InRange(nameof(options.SessionIdleDays), options.SessionIdleDays, 1, 90, failures);
            InRange(nameof(options.SessionAbsoluteDays), options.SessionAbsoluteDays, 1, 365, failures);
            InRange(nameof(options.MaxSessionsPerUser), options.MaxSessionsPerUser, 1, 100, failures);
            InRange(nameof(options.LockoutAttempts), options.LockoutAttempts, 3, 20, failures);
            InRange(nameof(options.LockoutMinutes), options.LockoutMinutes, 1, 1440, failures);
            InRange(nameof(options.SignInRequestsPerMinute), options.SignInRequestsPerMinute, 1, 10000, failures);

            if (options.SessionIdleDays > options.SessionAbsoluteDays)
            {
                failures.Add($"{Section}:{nameof(options.SessionIdleDays)} must not be greater than " +
                    $"{Section}:{nameof(options.SessionAbsoluteDays)}.");
            }

            var proxies = options.TrustedProxies ?? [];
            for (var index = 0; index < proxies.Length; index++)
            {
                if (!TryParseNetwork(proxies[index], out _))
                {
                    failures.Add($"{Section}:{nameof(options.TrustedProxies)}:{index} is not an IP address or a CIDR network.");
                }
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }

        /// <summary>
        /// Reads a <c>TrustedProxies</c> entry: a CIDR network (<c>10.0.0.0/8</c>), or a single address, which becomes
        /// a /32 or /128 network.
        /// </summary>
        public static bool TryParseNetwork(string? value, out IPNetwork network)
        {
            network = default;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            if (value.Contains('/'))
            {
                return IPNetwork.TryParse(value, out network);
            }

            if (!IPAddress.TryParse(value, out var address))
            {
                return false;
            }

            network = new IPNetwork(address, address.GetAddressBytes().Length * 8);
            return true;
        }

        /// <summary>Whether <paramref name="key"/> is the published key, compared by its SHA-256 hash.</summary>
        public static bool IsPublishedKey(string key) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) == PublishedSigningKeySha256;

        private void ValidateSigningKey(string? key, List<string> failures)
        {
            const string setting = $"{Section}:{nameof(IdentityConfiguration.SigningKey)}";

            if (string.IsNullOrEmpty(key))
            {
                if (!environment.IsDevelopment())
                {
                    failures.Add($"{setting} is required outside Development. Set it to a random value of at least " +
                        $"{MinimumKeyBytes} bytes (for example: openssl rand -base64 48).");
                }

                return;
            }

            if (Encoding.UTF8.GetByteCount(key) < MinimumKeyBytes)
            {
                failures.Add($"{setting} must be at least {MinimumKeyBytes} bytes in UTF-8.");
            }

            if (IsPublishedKey(key))
            {
                failures.Add($"{setting} is the published key from the Harmony repository, which anyone can use to " +
                    "sign tokens. Set a new random value.");
            }
        }

        private static void InRange(string property, int value, int minimum, int maximum, List<string> failures)
        {
            if (value < minimum || value > maximum)
            {
                failures.Add($"{Section}:{property} must be between {minimum} and {maximum}.");
            }
        }
    }
}
