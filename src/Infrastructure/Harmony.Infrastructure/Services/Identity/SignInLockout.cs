using Harmony.Application.Configurations;
using Harmony.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Services.Identity
{
    /// <summary>
    /// Locks an account after repeated failed sign-ins (spec #44, FR-333, FR-334, FR-356). It reads and writes
    /// <c>AccessFailedCount</c> and <c>LockoutEnd</c> itself and ignores <c>LockoutEnabled</c>, so accounts created
    /// before the upgrade are covered without a data migration. A failed update (a concurrent change of the same account)
    /// is ignored: the next failure counts.
    /// </summary>
    public sealed class SignInLockout(UserManager<HarmonyUser> users, IOptions<IdentityConfiguration> options, TimeProvider time)
    {
        private readonly IdentityConfiguration _settings = options.Value;

        /// <summary>Whether the account's lock has not ended yet.</summary>
        public bool IsLocked(HarmonyUser user) => user.LockoutEnd > time.GetUtcNow();

        /// <summary>
        /// Counts a failed sign-in; at <c>LockoutAttempts</c> the account is locked for <c>LockoutMinutes</c> and its
        /// count goes back to 0 (FR-333). Returns whether this failure locked the account.
        /// </summary>
        public async Task<bool> RecordFailureAsync(HarmonyUser user)
        {
            user.AccessFailedCount++;
            var locks = user.AccessFailedCount >= _settings.LockoutAttempts;
            if (locks)
            {
                user.LockoutEnd = time.GetUtcNow().AddMinutes(_settings.LockoutMinutes);
                user.AccessFailedCount = 0;
            }

            await users.UpdateAsync(user);
            return locks;
        }

        /// <summary>Sets the failed count back to 0 after a correct password (FR-356).</summary>
        public async Task ResetAsync(HarmonyUser user)
        {
            if (user.AccessFailedCount == 0)
            {
                return;
            }

            user.AccessFailedCount = 0;
            await users.UpdateAsync(user);
        }
    }
}
