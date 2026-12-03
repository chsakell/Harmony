using System.Security.Cryptography;
using System.Text;
using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Services.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Services.Identity
{
    /// <summary>
    /// Supplies the signing key from <c>IdentityConfiguration:SigningKey</c> (spec #44, FR-301, FR-302). In Development
    /// with no key it generates a random 64-byte key once per process and logs one Warning (FR-303, NFR-308), so every
    /// restart signs everyone out. Register it as a singleton.
    /// </summary>
    public sealed class SigningKeyProvider : ISigningKeyProvider
    {
        public SigningKeyProvider(
            IOptions<IdentityConfiguration> options,
            IHostEnvironment environment,
            ILogger<SigningKeyProvider> logger)
        {
            var configured = options.Value.SigningKey;
            if (!string.IsNullOrEmpty(configured))
            {
                Key = Encoding.UTF8.GetBytes(configured);
                return;
            }

            if (!environment.IsDevelopment())
            {
                // IdentityConfigurationValidator stops the Api before this; the check keeps a missing key from ever
                // turning into a random one outside Development.
                throw new InvalidOperationException(
                    $"{IdentityConfiguration.SectionName}:{nameof(IdentityConfiguration.SigningKey)} is required outside Development.");
            }

            Key = RandomNumberGenerator.GetBytes(64);
            logger.LogWarning(
                "{Setting} is not set, so the Api signs tokens with a random key made at startup and every restart " +
                "signs everyone out. Set it to keep sign-ins across restarts.",
                $"{IdentityConfiguration.SectionName}:{nameof(IdentityConfiguration.SigningKey)}");
        }

        public byte[] Key { get; }
    }
}
