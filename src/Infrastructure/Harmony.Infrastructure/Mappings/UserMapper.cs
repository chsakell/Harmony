using Harmony.Application.DTO;
using Harmony.Application.Responses;
using Harmony.Persistence.Identity;
using Riok.Mapperly.Abstractions;

namespace Harmony.Infrastructure.Mappings
{
    /// <summary>
    /// Maps an identity user to its response and its public information (Mapperly, source-generated). It keeps
    /// AutoMapper's output (spec #46, FR-404): a null user gives null, and a null list gives an empty one. A destination
    /// member that nothing fills must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything else fails the
    /// build (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class UserMapper
    {
        public static partial UserResponse? ToUserResponse(HarmonyUser? user);

        public static partial UserPublicInfo? ToUserPublicInfo(HarmonyUser? user);

        public static List<UserResponse> ToUserResponses(IEnumerable<HarmonyUser>? users) =>
            users is null ? [] : [.. users.Select(user => ToUserResponse(user)!)];
    }
}
