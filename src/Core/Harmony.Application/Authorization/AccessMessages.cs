namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The refusal messages of the authorization step (spec #27, NFR-205), and the marker type of their localizer: the
    /// step is generic, so it cannot use its own type.
    /// </summary>
    public sealed class AccessMessages
    {
        public const string NotFound = "The requested item was not found.";

        public const string Forbidden = "You are not authorized to access this resource.";

        private AccessMessages()
        {
        }
    }
}
