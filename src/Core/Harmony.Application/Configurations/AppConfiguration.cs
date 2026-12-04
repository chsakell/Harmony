namespace Harmony.Application.Configurations
{
    /// <summary>
    /// Application settings. The JWT signing key moved to <see cref="IdentityConfiguration.SigningKey"/>
    /// (spec #44, FR-309): a value left in <c>AppConfiguration:Secret</c> is ignored.
    /// </summary>
    public class AppConfiguration
    {
        public bool BehindSSLProxy { get; set; }
        public string ProxyIP { get; set; }
        public string ApplicationUrl { get; set; }
    }
}
