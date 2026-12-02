namespace Harmony.Integrations.SourceControl.Configurations
{
    /// <summary>
    /// GitHub webhook settings, read from the <c>GitHubConfiguration</c> section
    /// (environment variables <c>GitHubConfiguration__WebhookSecret</c>, <c>GitHubConfiguration__WebhookLockTimeout</c>).
    /// </summary>
    public class GitHubConfiguration
    {
        /// <summary>
        /// The secret set on the GitHub webhook. Every delivery must carry an <c>X-Hub-Signature-256</c> made with it.
        /// While it is empty, every delivery is refused with 503.
        /// </summary>
        public string? WebhookSecret { get; set; }

        /// <summary>
        /// How long a delivery waits for another delivery of the same repository to finish before it is answered
        /// with 503. GitHub stops waiting for a response after 10 seconds.
        /// </summary>
        public TimeSpan WebhookLockTimeout { get; set; } = TimeSpan.FromSeconds(5);
    }
}
