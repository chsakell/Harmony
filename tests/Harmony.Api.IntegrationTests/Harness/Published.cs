namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Values that were committed to the repository and so are public (spec #44). Tests need them to prove that the
    /// Api refuses them; production code knows the key only by its SHA-256 hash (NFR-301).
    /// </summary>
    /// <remarks>Internal: <c>Harmony.Infrastructure.UnitTests</c> compiles this file too, and a public type in two
    /// assemblies would be ambiguous to a project that references both.</remarks>
    internal static class Published
    {
        /// <summary>The signing key committed in appsettings.json until #44 (FR-352).</summary>
        public const string SigningKey = "JeSvMeXtj/4y0WxPOP8qX4014QO7sgBtxxJqgOYZ7YSmVuKMRz9fmhv5ZW4M7SwJ";
    }
}
