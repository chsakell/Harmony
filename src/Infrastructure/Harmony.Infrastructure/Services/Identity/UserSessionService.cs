using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Services.Identity
{
    /// <summary>
    /// Sessions in <c>identity.UserSessions</c> (spec #44, US3). A renewal token is 32 random bytes, Base64Url-encoded
    /// for the client; the row keeps the upper-case hex SHA-256 of that text (NFR-302). Time comes from
    /// <see cref="TimeProvider"/>. A session has expired when now is past its idle or absolute expiry.
    /// </summary>
    public sealed class UserSessionService(
        HarmonyContext context,
        IOptions<IdentityConfiguration> options,
        TimeProvider time) : IUserSessionService
    {
        private IdentityConfiguration Settings => options.Value;

        public async Task<IssuedSession> StartAsync(string userId)
        {
            var now = Now();

            await context.UserSessions
                .Where(session => session.UserId == userId && (session.IdleExpiresUtc < now || session.AbsoluteExpiresUtc < now))
                .ExecuteDeleteAsync();

            var live = await context.UserSessions
                .Where(session => session.UserId == userId)
                .OrderBy(session => session.LastUsedUtc)
                .Select(session => session.Id)
                .ToListAsync();
            var excess = live.Count - (Settings.MaxSessionsPerUser - 1);
            if (excess > 0)
            {
                var ended = live.Take(excess).ToList();
                await context.UserSessions.Where(session => ended.Contains(session.Id)).ExecuteDeleteAsync();
            }

            var token = NewToken();
            var started = new UserSession
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TokenHash = Hash(token),
                StartedUtc = now,
                LastUsedUtc = now,
                IdleExpiresUtc = now.AddDays(Settings.SessionIdleDays),
                AbsoluteExpiresUtc = now.AddDays(Settings.SessionAbsoluteDays),
            };
            context.UserSessions.Add(started);
            await context.SaveChangesAsync();
            context.Entry(started).State = EntityState.Detached;

            return new IssuedSession(token, Earlier(started.IdleExpiresUtc, started.AbsoluteExpiresUtc));
        }

        public async Task<Guid?> FindLiveAsync(string userId, string renewalToken)
        {
            if (string.IsNullOrEmpty(renewalToken))
            {
                return null;
            }

            var hash = Hash(renewalToken);
            var session = await context.UserSessions.AsNoTracking().SingleOrDefaultAsync(row => row.TokenHash == hash);
            if (session is null || session.UserId != userId)
            {
                return null;
            }

            var now = Now();
            if (now > session.IdleExpiresUtc || now > session.AbsoluteExpiresUtc)
            {
                await EndAsync(session.Id);
                return null;
            }

            return session.Id;
        }

        public async Task<IssuedSession?> RotateAsync(Guid sessionId, string renewalToken)
        {
            var absoluteExpires = await context.UserSessions.Where(row => row.Id == sessionId)
                .Select(row => (DateTime?)row.AbsoluteExpiresUtc)
                .SingleOrDefaultAsync();
            if (absoluteExpires is null)
            {
                return null;
            }

            var now = Now();
            var oldHash = Hash(renewalToken);
            var token = NewToken();
            var newHash = Hash(token);
            var idleExpires = now.AddDays(Settings.SessionIdleDays);

            // Compare-and-swap on the old hash: of two renewals with the same token, only one succeeds (FR-355).
            var updated = await context.UserSessions
                .Where(row => row.Id == sessionId && row.TokenHash == oldHash)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.TokenHash, newHash)
                    .SetProperty(row => row.LastUsedUtc, now)
                    .SetProperty(row => row.IdleExpiresUtc, idleExpires));

            return updated == 1 ? new IssuedSession(token, Earlier(idleExpires, absoluteExpires.Value)) : null;
        }

        public Task EndAsync(Guid sessionId) =>
            context.UserSessions.Where(row => row.Id == sessionId).ExecuteDeleteAsync();

        public Task<int> DeleteExpiredAsync()
        {
            var now = Now();
            return context.UserSessions
                .Where(row => row.IdleExpiresUtc < now || row.AbsoluteExpiresUtc < now)
                .ExecuteDeleteAsync();
        }

        /// <summary>The stored form of a renewal token: upper-case hex SHA-256 of its UTF-8 bytes.</summary>
        internal static string Hash(string renewalToken) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(renewalToken)));

        private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;

        private DateTime Now() => time.GetUtcNow().UtcDateTime;
    }
}
