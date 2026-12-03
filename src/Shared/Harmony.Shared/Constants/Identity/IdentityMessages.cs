namespace Harmony.Shared.Constants.Identity
{
    /// <summary>The messages of sign-in and renewal answers, shared by the Api and the client (spec #44).</summary>
    public static class IdentityMessages
    {
        /// <summary>
        /// The one answer for an unknown account, a wrong password, a locked account and, outside Development, the
        /// published password (FR-335, FR-316).
        /// </summary>
        public const string GenericSignInFailure =
            "The email or password is incorrect, or the account is temporarily locked after too many failed attempts.";

        /// <summary>The answer of a rate-limited sign-in (FR-330).</summary>
        public const string TooManySignInAttempts = "Too many sign-in attempts. Try again later.";

        /// <summary>The correct password of an inactive account (FR-336).</summary>
        public const string UserNotActive = "User Not Active. Please contact the administrator.";

        /// <summary>The correct password of an active account whose email is not confirmed (FR-336).</summary>
        public const string EmailNotConfirmed = "E-Mail not confirmed.";

        /// <summary>Every refused renewal (FR-327).</summary>
        public const string InvalidClientToken = "Invalid Client Token.";
    }
}
