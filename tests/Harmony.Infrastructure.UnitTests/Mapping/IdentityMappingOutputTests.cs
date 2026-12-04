using Harmony.Application.Requests.Identity;
using Harmony.Persistence.Identity;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The pre-change output of the identity mappings in use (spec #46, FR-404): every source member holds a distinct
    /// value and every destination member is asserted; a null source gives null, as the services expect.
    /// Committed passing against AutoMapper before it was replaced.
    /// </summary>
    [Trait("Requirement", "FR-404")]
    public class IdentityMappingOutputTests
    {
        private static readonly DateTime Created = new(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);

        [Fact]
        public void Map_HarmonyUserToUserResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToUserResponse(User()).ShouldNotBeNull();

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe("user-id"),
                () => response.UserName.ShouldBe("user.name"),
                () => response.FirstName.ShouldBe("First"),
                () => response.LastName.ShouldBe("Last"),
                () => response.Email.ShouldBe("user@example.com"),
                () => response.IsActive.ShouldBeFalse(),
                () => response.EmailConfirmed.ShouldBeTrue(),
                () => response.PhoneNumber.ShouldBe("+30 210 000 0000"),
                () => response.ProfilePicture.ShouldBe("pictures/user.png"));
        }

        [Fact]
        public void Map_HarmonyUserToUserPublicInfo_AllMembersMatchPreChangeOutput()
        {
            var info = MapperUnderTest.ToUserPublicInfo(User()).ShouldNotBeNull();

            info.ShouldSatisfyAllConditions(
                () => info.UserName.ShouldBe("user.name"),
                () => info.FirstName.ShouldBe("First"),
                () => info.LastName.ShouldBe("Last"),
                () => info.ProfilePicture.ShouldBe("pictures/user.png"),
                () => info.FullName.ShouldBe("First Last"));
        }

        [Fact]
        public void Map_HarmonyRoleToRoleResponse_AllMembersMatchPreChangeOutput()
        {
            var role = new HarmonyRole("Administrator", "Role description")
            {
                Id = "role-id",
                NormalizedName = "ADMINISTRATOR",
                ConcurrencyStamp = "role-stamp",
                DateCreated = Created,
                DateUpdated = Created.AddDays(1),
                RoleClaims = [RoleClaim()],
            };

            var response = MapperUnderTest.ToRoleResponse(role).ShouldNotBeNull();

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe("role-id"),
                () => response.Name.ShouldBe("Administrator"),
                () => response.Description.ShouldBe("Role description"));
        }

        [Fact]
        public void Map_HarmonyRoleClaimToRoleClaimResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToRoleClaimResponse(RoleClaim()).ShouldNotBeNull();

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe(17),
                () => response.RoleId.ShouldBe("role-id"),
                () => response.Type.ShouldBe("Permission"),
                () => response.Value.ShouldBe("Permissions.Users.View"),
                () => response.Description.ShouldBe("Claim description"),
                () => response.Group.ShouldBe("Claim group"),
                () => response.Selected.ShouldBeFalse());
        }

        [Fact]
        public void Map_RoleClaimRequestToHarmonyRoleClaim_AllMembersMatchPreChangeOutput()
        {
            var request = new RoleClaimRequest
            {
                Id = 23,
                RoleId = "request-role-id",
                Type = "Permission",
                Value = "Permissions.Roles.Edit",
                Description = "Request description",
                Group = "Request group",
                Selected = true,
            };

            var claim = MapperUnderTest.ToHarmonyRoleClaim(request);

            claim.ShouldSatisfyAllConditions(
                () => claim.Id.ShouldBe(23),
                () => claim.RoleId.ShouldBe("request-role-id"),
                () => claim.ClaimType.ShouldBe("Permission"),
                () => claim.ClaimValue.ShouldBe("Permissions.Roles.Edit"),
                () => claim.Description.ShouldBe("Request description"),
                () => claim.Group.ShouldBe("Request group"),
                () => claim.CreatedBy.ShouldBeNull(),
                () => claim.DateCreated.ShouldBe(default),
                () => claim.LastModifiedBy.ShouldBeNull(),
                () => claim.DateUpdated.ShouldBeNull(),
                () => claim.Role.ShouldBeNull());
        }

        [Fact]
        public void Map_NullUser_ReturnsNull()
        {
            MapperUnderTest.ToUserResponse(null).ShouldBeNull();
        }

        [Fact]
        public void Map_NullUserToUserPublicInfo_ReturnsNull()
        {
            MapperUnderTest.ToUserPublicInfo(null).ShouldBeNull();
        }

        [Fact]
        public void Map_NullRole_ReturnsNull()
        {
            MapperUnderTest.ToRoleResponse(null).ShouldBeNull();
        }

        [Fact]
        public void Map_NullRoleClaim_ReturnsNull()
        {
            MapperUnderTest.ToRoleClaimResponse(null).ShouldBeNull();
        }

        private static HarmonyUser User() => new()
        {
            Id = "user-id",
            UserName = "user.name",
            NormalizedUserName = "USER.NAME",
            Email = "user@example.com",
            NormalizedEmail = "USER@EXAMPLE.COM",
            EmailConfirmed = true,
            PasswordHash = "password-hash",
            SecurityStamp = "security-stamp",
            ConcurrencyStamp = "concurrency-stamp",
            PhoneNumber = "+30 210 000 0000",
            PhoneNumberConfirmed = true,
            TwoFactorEnabled = true,
            LockoutEnd = Created.AddDays(2),
            LockoutEnabled = true,
            AccessFailedCount = 3,
            FirstName = "First",
            LastName = "Last",
            DateCreated = Created,
            DateUpdated = Created.AddDays(3),
            LastModifiedBy = "modifier",
            IsDeleted = true,
            DeletedOn = Created.AddDays(4),
            IsActive = false,
            RefreshToken = "refresh-token",
            RefreshTokenExpiryTime = Created.AddDays(5),
            ProfilePicture = "pictures/user.png",
            Workspaces = [],
            AccessWorkspaces = [],
            Boards = [],
            AccessBoards = [],
            BoardLists = [],
            Cards = [],
            CheckLists = [],
            Comments = [],
            AccessCards = [],
            CardActivities = [],
        };

        private static HarmonyRoleClaim RoleClaim() => new("Claim description", "Claim group")
        {
            Id = 17,
            RoleId = "role-id",
            ClaimType = "Permission",
            ClaimValue = "Permissions.Users.View",
            CreatedBy = "creator",
            DateCreated = Created,
            LastModifiedBy = "modifier",
            DateUpdated = Created.AddDays(1),
        };
    }
}
