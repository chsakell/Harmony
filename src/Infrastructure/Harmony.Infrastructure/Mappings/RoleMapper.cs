using Harmony.Application.Responses;
using Harmony.Persistence.Identity;
using Riok.Mapperly.Abstractions;

namespace Harmony.Infrastructure.Mappings
{
    /// <summary>
    /// Maps an identity role to its response (Mapperly, source-generated). It keeps AutoMapper's output (spec #46,
    /// FR-404): a null role gives null, and a null list gives an empty one. A destination member that nothing fills
    /// must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything else fails the build (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class RoleMapper
    {
        public static partial RoleResponse? ToRoleResponse(HarmonyRole? role);

        public static List<RoleResponse> ToRoleResponses(IEnumerable<HarmonyRole>? roles) =>
            roles is null ? [] : [.. roles.Select(role => ToRoleResponse(role)!)];
    }
}
