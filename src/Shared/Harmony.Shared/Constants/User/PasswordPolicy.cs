namespace Harmony.Shared.Constants.User
{
    /// <summary>
    /// The one password policy for registration, password change and reset, the initial administrator and the client
    /// forms (spec #44, FR-337, FR-338, FR-357): 12 to 128 characters counted as .NET string length, no rule on
    /// character classes, not the published password, and not the account's email or username (ignoring case).
    /// Sign-in does not apply it to existing passwords (FR-339).
    /// </summary>
    public static class PasswordPolicy
    {
        public const int MinimumLength = 12;

        public const int MaximumLength = 128;

        /// <summary>The hint the client shows next to a new-password field.</summary>
        public const string HelperText = "12 to 128 characters. Not your email or username.";

        public const string TooShortMessage = "The password must be at least 12 characters long.";

        public const string TooLongMessage = "The password must be at most 128 characters long.";

        public const string PublishedMessage = "The password is a published default password that anyone can look up. Choose another one.";

        public const string AccountNameMessage = "The password must not be your email or username.";

        /// <summary>One message per rule <paramref name="password"/> breaks; empty when it meets the policy. No message contains the password.</summary>
        /// <param name="email">The account's email, or null when there is none yet.</param>
        /// <param name="userName">The account's username, or null when there is none yet.</param>
        public static IReadOnlyList<string> Check(string password, string? email, string? userName)
        {
            var messages = new List<string>();
            password ??= string.Empty;

            if (password.Length < MinimumLength)
            {
                messages.Add(TooShortMessage);
            }

            if (password.Length > MaximumLength)
            {
                messages.Add(TooLongMessage);
            }

            if (string.Equals(password, UserConstants.DefaultPassword, StringComparison.Ordinal))
            {
                messages.Add(PublishedMessage);
            }

            if (Matches(password, email) || Matches(password, userName))
            {
                messages.Add(AccountNameMessage);
            }

            return messages;
        }

        private static bool Matches(string password, string? accountName) =>
            !string.IsNullOrEmpty(accountName) && string.Equals(password, accountName, StringComparison.OrdinalIgnoreCase);
    }
}
