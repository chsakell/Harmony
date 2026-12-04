using Harmony.Application.Requests.Identity;
using Harmony.Shared.Wrapper;
using System.Security.Claims;

namespace Harmony.Client.Infrastructure.Managers.Identity.Authentication
{
    public interface IAuthenticationManager : IManager
    {
        Task<IResult> Login(TokenRequest model);

        Task<IResult> Logout();

        /// <summary>
        /// Sends one renewal and, when the Api accepts it, stores the new tokens and returns the new access token; null
        /// when the Api refuses it. Called only by <c>TokenRenewalCoordinator</c> (spec #44, US5).
        /// </summary>
        Task<string> RenewAsync(string accessToken, string renewalToken);

        Task<ClaimsPrincipal> CurrentUser();
    }
}