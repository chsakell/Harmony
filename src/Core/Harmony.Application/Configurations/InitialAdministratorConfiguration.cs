namespace Harmony.Application.Configurations
{
    /// <summary>
    /// The first administrator account of an install outside Development (spec #44, FR-313 to FR-315). Both values
    /// or neither; ignored in Development. The password is secret.
    /// </summary>
    public class InitialAdministratorConfiguration
    {
        public const string SectionName = "InitialAdministrator";

        public string Email { get; set; }

        public string Password { get; set; }
    }
}
