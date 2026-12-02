using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace Harmony.Integrations.SourceControl.Webhooks
{
    /// <summary>
    /// Checks the <c>X-Hub-Signature-256</c> header GitHub sends with each delivery: <c>sha256=</c> followed by the hex
    /// HMAC-SHA256 of the raw body under the webhook secret
    /// (https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries).
    /// </summary>
    public static class GitHubWebhookSignature
    {
        private const string Prefix = "sha256=";

        public static bool IsValid(string secret, ReadOnlySpan<byte> body, string? header)
        {
            if (header is null || !header.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            Span<byte> received = stackalloc byte[HMACSHA256.HashSizeInBytes];
            var status = Convert.FromHexString(header.AsSpan(Prefix.Length), received, out var charsConsumed, out var bytesWritten);

            if (status != OperationStatus.Done
                || charsConsumed != header.Length - Prefix.Length
                || bytesWritten != HMACSHA256.HashSizeInBytes)
            {
                return false;
            }

            Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body, expected);

            return CryptographicOperations.FixedTimeEquals(expected, received);
        }
    }
}
