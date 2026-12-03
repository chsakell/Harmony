using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Services.Identity;
using Microsoft.Extensions.Logging;

namespace Harmony.Infrastructure.Seed
{
    /// <summary>
    /// At startup, after the other seeders, deletes every session past its idle or absolute expiry (spec #44, FR-328,
    /// NFR-305), so sessions of users who never sign in again do not stay stored.
    /// </summary>
    public class ExpiredSessionCleanup(IUserSessionService sessions, ILogger<ExpiredSessionCleanup> logger) : IDatabaseSeeder
    {
        public int Order => 10;

        public async Task Initialize()
        {
            var deleted = await sessions.DeleteExpiredAsync();
            if (deleted > 0)
            {
                logger.LogInformation("Deleted {Count} expired sessions.", deleted);
            }
        }
    }
}
