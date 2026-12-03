using System.IdentityModel.Tokens.Jwt;
using Blazored.LocalStorage;
using Harmony.Client.Infrastructure.Managers;
using Harmony.Client.Infrastructure.Managers.Identity.Authentication;
using Harmony.Shared.Storage;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace Harmony.Client.Infrastructure.Authentication
{
    /// <summary>Gives each outgoing request a fresh access token (spec #44, US5).</summary>
    public interface ITokenRenewalCoordinator : IManager
    {
        /// <summary>
        /// The access token to send: the stored one, or a renewed one when it expires within a minute (FR-358). Null
        /// when the user is not signed in, or was signed out because the session could not be renewed (FR-342).
        /// </summary>
        Task<string> EnsureFreshTokenAsync();
    }

    /// <summary>
    /// Renews the access token once for every request that needs it at the same time (FR-340): the first caller starts
    /// the renewal and the others await the same task. A refused renewal is not the end yet: another browser tab may
    /// have renewed the same session first, so storage is re-read up to three times, 500 ms apart, for a newer renewal
    /// token (FR-341). Only then is the user signed out, once, with one message and the start page (FR-342). A successful
    /// renewal shows nothing (FR-343).
    /// </summary>
    public sealed class TokenRenewalCoordinator : ITokenRenewalCoordinator
    {
        private static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan RereadInterval = TimeSpan.FromMilliseconds(500);
        private const int Rereads = 3;

        private readonly ILocalStorageService _storage;
        private readonly IAuthenticationManager _authentication;
        private readonly ISnackbar _snackbar;
        private readonly NavigationManager _navigation;
        private readonly IStringLocalizer<TokenRenewalCoordinator> _localizer;
        private readonly TimeProvider _time;
        private readonly Func<TimeSpan, Task> _delay;
        private readonly Lock _gate = new();
        private Task<string> _renewal;

        public TokenRenewalCoordinator(ILocalStorageService storage, IAuthenticationManager authentication, ISnackbar snackbar,
            NavigationManager navigation, IStringLocalizer<TokenRenewalCoordinator> localizer)
            : this(storage, authentication, snackbar, navigation, localizer, TimeProvider.System, Task.Delay)
        {
        }

        internal TokenRenewalCoordinator(ILocalStorageService storage, IAuthenticationManager authentication, ISnackbar snackbar,
            NavigationManager navigation, IStringLocalizer<TokenRenewalCoordinator> localizer, TimeProvider time,
            Func<TimeSpan, Task> delay)
        {
            _storage = storage;
            _authentication = authentication;
            _snackbar = snackbar;
            _navigation = navigation;
            _localizer = localizer;
            _time = time;
            _delay = delay;
        }

        public async Task<string> EnsureFreshTokenAsync()
        {
            var (accessToken, renewalToken) = await ReadTokensAsync();
            if (string.IsNullOrEmpty(renewalToken) || !ExpiresSoon(accessToken))
            {
                return accessToken;
            }

            Task<string> renewal;
            lock (_gate)
            {
                // A finished renewal is not reused: its token may itself be about to expire by now.
                if (_renewal is null || _renewal.IsCompleted)
                {
                    _renewal = RenewAsync();
                }

                renewal = _renewal;
            }

            return await renewal;
        }

        private async Task<string> RenewAsync()
        {
            // Read again: a caller may have read the tokens before the previous renewal stored new ones.
            var (accessToken, renewalToken) = await ReadTokensAsync();
            if (string.IsNullOrEmpty(renewalToken) || !ExpiresSoon(accessToken))
            {
                return accessToken;
            }

            var renewed = await TryRenewAsync(accessToken, renewalToken);
            if (!string.IsNullOrEmpty(renewed))
            {
                return renewed;
            }

            for (var reread = 0; reread < Rereads; reread++)
            {
                await _delay(RereadInterval);
                var (storedAccessToken, storedRenewalToken) = await ReadTokensAsync();
                if (!string.IsNullOrEmpty(storedRenewalToken) && storedRenewalToken != renewalToken)
                {
                    return storedAccessToken;
                }
            }

            await _authentication.Logout();
            _snackbar.Add(_localizer["You are Logged Out."], Severity.Error);
            _navigation.NavigateTo("/");
            return null;
        }

        /// <summary>
        /// The new access token, or null when the Api refused the renewal, could not be reached, did not answer in
        /// time (HttpClient's timeout is a <see cref="TaskCanceledException"/>) or answered with a body that is not JSON.
        /// </summary>
        private async Task<string> TryRenewAsync(string accessToken, string renewalToken)
        {
            try
            {
                return await _authentication.RenewAsync(accessToken, renewalToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                Console.WriteLine(exception.Message);
                return null;
            }
        }

        private async Task<(string AccessToken, string RenewalToken)> ReadTokensAsync() =>
            (await _storage.GetItemAsync<string>(StorageConstants.Local.AuthToken),
                await _storage.GetItemAsync<string>(StorageConstants.Local.RefreshToken));

        /// <summary>Whether the token expires within a minute or has expired; a token that cannot be read counts as expired.</summary>
        private bool ExpiresSoon(string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                return true;
            }

            try
            {
                var expires = new JwtSecurityTokenHandler().ReadJwtToken(accessToken).ValidTo;
                return new DateTimeOffset(expires, TimeSpan.Zero) - _time.GetUtcNow() <= RenewalMargin;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
    }
}
