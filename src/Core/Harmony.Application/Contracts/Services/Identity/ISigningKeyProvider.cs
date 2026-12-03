namespace Harmony.Application.Contracts.Services.Identity
{
    /// <summary>
    /// The one HS256 key that signs and validates the Api's access tokens (spec #44; ADR 2026-12-03 identity tokens
    /// and sessions, point 1). A singleton, so the bearer check and token issue always use the same key.
    /// </summary>
    public interface ISigningKeyProvider
    {
        /// <summary>The key bytes: the UTF-8 bytes of <c>IdentityConfiguration:SigningKey</c>, or a random Development key.</summary>
        byte[] Key { get; }
    }
}
