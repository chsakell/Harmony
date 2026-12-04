using AutoMapper;
using Harmony.Application.DTO;
using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;
using Harmony.Infrastructure.Mappings;
using Harmony.Persistence.Identity;

namespace Harmony.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The only place an identity mapping test touches the mapper (spec #46, FR-404). It calls AutoMapper, configured
    /// with the Infrastructure profiles, until R-14 switches this file to the Mapperly methods.
    /// </summary>
    public static class MapperUnderTest
    {
        private static readonly IMapper Mapper =
            new MapperConfiguration(config => config.AddMaps(typeof(UserProfile).Assembly)).CreateMapper();

        public static UserResponse? ToUserResponse(HarmonyUser? user) => Mapper.Map<UserResponse>(user);

        public static UserPublicInfo? ToUserPublicInfo(HarmonyUser? user) => Mapper.Map<UserPublicInfo>(user);

        public static RoleResponse? ToRoleResponse(HarmonyRole? role) => Mapper.Map<RoleResponse>(role);

        public static RoleClaimResponse? ToRoleClaimResponse(HarmonyRoleClaim? roleClaim) =>
            Mapper.Map<RoleClaimResponse>(roleClaim);

        public static HarmonyRoleClaim ToHarmonyRoleClaim(RoleClaimRequest request) => Mapper.Map<HarmonyRoleClaim>(request);
    }
}
