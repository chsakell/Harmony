using System.Collections.Concurrent;
using Harmony.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Records every password-hash verification the host performs, by the password given, so parallel tests that each
    /// send their own password do not count each other's (spec #44, NFR-304). Test-only: the factory puts
    /// <see cref="CountingHasher"/> in place of Identity's hasher.
    /// </summary>
    public sealed class PasswordHashCounter
    {
        private readonly ConcurrentQueue<(string? UserId, string Password)> verifications = new();

        /// <summary>How many verifications were given <paramref name="password"/>, for any account.</summary>
        public int Count(string password) => verifications.Count(entry => entry.Password == password);

        /// <summary>How many verifications were given <paramref name="password"/> for the account <paramref name="userId"/>.</summary>
        public int Count(string userId, string password) =>
            verifications.Count(entry => entry.UserId == userId && entry.Password == password);

        /// <summary>Identity's own hasher, which also records each verification in <paramref name="counter"/>.</summary>
        public sealed class CountingHasher(PasswordHashCounter counter, IOptions<PasswordHasherOptions> options)
            : PasswordHasher<HarmonyUser>(options)
        {
            public override PasswordVerificationResult VerifyHashedPassword(HarmonyUser user, string hashedPassword, string providedPassword)
            {
                counter.verifications.Enqueue((user?.Id, providedPassword));
                return base.VerifyHashedPassword(user!, hashedPassword, providedPassword);
            }
        }
    }
}
