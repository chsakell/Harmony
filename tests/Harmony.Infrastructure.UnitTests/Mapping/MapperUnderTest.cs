using Harmony.Application.DTO;
using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;
using Harmony.Infrastructure.Mappings;
using Harmony.Persistence.Identity;

namespace Harmony.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The only place an identity mapping test touches the mapper (spec #46, FR-404). It called AutoMapper until R-14
    /// switched it to <see cref="UserMapper"/>, <see cref="RoleMapper"/> and <see cref="RoleClaimMapper"/>; no test
    /// body or expected value changed with it.
    /// </summary>
    public static class MapperUnderTest
    {
        public static UserResponse? ToUserResponse(HarmonyUser? user) => UserMapper.ToUserResponse(user);

        public static UserPublicInfo? ToUserPublicInfo(HarmonyUser? user) => UserMapper.ToUserPublicInfo(user);

        public static RoleResponse? ToRoleResponse(HarmonyRole? role) => RoleMapper.ToRoleResponse(role);

        public static RoleClaimResponse? ToRoleClaimResponse(HarmonyRoleClaim? roleClaim) =>
            RoleClaimMapper.ToRoleClaimResponse(roleClaim);

        public static HarmonyRoleClaim ToHarmonyRoleClaim(RoleClaimRequest request) =>
            RoleClaimMapper.ToHarmonyRoleClaim(request);
    }
}
