using Harmony.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Harmony.Persistence.Configurations.Identity
{
    /// <summary>
    /// EF Core entity configuration for user sessions (spec #44): <c>identity.UserSessions</c>, a unique token hash,
    /// an index on the user, and deleted with the user.
    /// </summary>
    public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
    {
        public void Configure(EntityTypeBuilder<UserSession> builder)
        {
            builder.ToTable("UserSessions", "identity");

            builder.HasKey(session => session.Id);

            builder.Property(session => session.TokenHash).HasMaxLength(64).IsRequired();
            builder.HasIndex(session => session.TokenHash).IsUnique();

            builder.Property(session => session.UserId).IsRequired();
            builder.HasIndex(session => session.UserId);

            builder.HasOne<HarmonyUser>()
                .WithMany()
                .HasForeignKey(session => session.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
