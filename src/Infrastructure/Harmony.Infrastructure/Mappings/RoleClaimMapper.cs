using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;
using Harmony.Persistence.Identity;
using Riok.Mapperly.Abstractions;

namespace Harmony.Infrastructure.Mappings
{
    /// <summary>
    /// Maps an identity role claim to its response, and a role claim request to the entity (Mapperly,
    /// source-generated). It keeps AutoMapper's output (spec #46, FR-404): the claim's type and value travel as
    /// <c>Type</c> and <c>Value</c>, a null claim gives null, and a null list gives an empty one. A destination member
    /// that nothing fills must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything else fails the build
    /// (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class RoleClaimMapper
    {
        /// <summary><c>Selected</c> is set by the caller that compares the claim with a role's claims.</summary>
        [MapProperty(nameof(HarmonyRoleClaim.ClaimType), nameof(RoleClaimResponse.Type))]
        [MapProperty(nameof(HarmonyRoleClaim.ClaimValue), nameof(RoleClaimResponse.Value))]
        [MapperIgnoreTarget(nameof(RoleClaimResponse.Selected))]
        public static partial RoleClaimResponse? ToRoleClaimResponse(HarmonyRoleClaim? roleClaim);

        public static List<RoleClaimResponse> ToRoleClaimResponses(IEnumerable<HarmonyRoleClaim>? roleClaims) =>
            roleClaims is null ? [] : [.. roleClaims.Select(roleClaim => ToRoleClaimResponse(roleClaim)!)];

        /// <summary>The audit members and the role are left for the database context and the caller.</summary>
        [MapProperty(nameof(RoleClaimRequest.Type), nameof(HarmonyRoleClaim.ClaimType))]
        [MapProperty(nameof(RoleClaimRequest.Value), nameof(HarmonyRoleClaim.ClaimValue))]
        [MapperIgnoreTarget(nameof(HarmonyRoleClaim.CreatedBy))]
        [MapperIgnoreTarget(nameof(HarmonyRoleClaim.DateCreated))]
        [MapperIgnoreTarget(nameof(HarmonyRoleClaim.LastModifiedBy))]
        [MapperIgnoreTarget(nameof(HarmonyRoleClaim.DateUpdated))]
        [MapperIgnoreTarget(nameof(HarmonyRoleClaim.Role))]
        public static partial HarmonyRoleClaim ToHarmonyRoleClaim(RoleClaimRequest request);
    }
}
