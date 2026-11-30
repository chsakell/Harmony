using Harmony.Application.Features.Automations.Commands.CreateAutomation;
using Harmony.Application.Features.Automations.Commands.RemoveAutomation;
using Harmony.Application.Features.Automations.Commands.ToggleAutomation;
using Harmony.Application.Features.Automations.Queries.GetAutomations;
using Harmony.Application.Features.Automations.Queries.GetAutomationTemplates;
using Harmony.Application.Features.Boards.Queries.GetUserBoards;
using Harmony.Application.Features.Search.Queries.GlobalSearch;
using Harmony.Application.Features.Search.Queries.InitAdvancedSearch;
using Harmony.Application.Features.Users.Commands.UpdatePassword;
using Harmony.Application.Features.Users.Commands.UpdateProfile;
using Harmony.Application.Features.Users.Commands.UpdateUserNotifications;
using Harmony.Application.Features.Users.Commands.UploadProfilePicture;
using Harmony.Application.Features.Users.Queries.GetUser;
using Harmony.Application.Features.Users.Queries.GetUserNotifications;
using Harmony.Application.Features.Workspaces.Queries.GetAllForUser;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>Why a request type declares no access (spec #27, NFR-202).</summary>
    internal enum UndeclaredCategory
    {
        /// <summary>The caller's own data; the handler takes the user from the login.</summary>
        Self,

        /// <summary>Open without a login, on purpose (a public matrix line).</summary>
        Public,

        /// <summary>Roles and user administration, guarded by a permission (spec #25).</summary>
        Administration,

        /// <summary>
        /// Sent by no controller: only by gRPC services, handlers or background work. Not in the spec's list; recorded as
        /// a plan decision so the scan stays complete.
        /// </summary>
        Internal,
    }

    /// <summary>
    /// The request types that declare no access, each with its category and the reviewed reason. Every other request
    /// type of the Application assembly declares its access, so a new request is closed until it does (fail closed).
    /// </summary>
    internal static class UndeclaredRequests
    {
        public static readonly IReadOnlyDictionary<Type, (UndeclaredCategory Category, string Reason)> All =
            new Dictionary<Type, (UndeclaredCategory Category, string Reason)>
            {
                [typeof(GetUserBoardsQuery)] = (UndeclaredCategory.Self, "GET api/Board/userboards lists the boards the login can reach"),
                [typeof(GetUserWorkspacesQuery)] = (UndeclaredCategory.Self, "GET api/Workspace lists the workspaces of the login"),
                [typeof(GlobalSearchQuery)] = (UndeclaredCategory.Self, "GET api/Search searches the login's visible boards (FR-210)"),
                [typeof(InitAdvancedSearchQuery)] = (UndeclaredCategory.Self, "GET api/Search/advanced lists the login's own boards"),
                [typeof(GetUserQuery)] = (UndeclaredCategory.Self, "GET api/identity/account reads the login's own account"),
                [typeof(UpdatePasswordCommand)] = (UndeclaredCategory.Self, "PUT api/identity/account/ChangePassword changes the login's own password"),
                [typeof(UpdateProfileCommand)] = (UndeclaredCategory.Self, "PUT api/identity/account/UpdateProfile changes the login's own profile"),
                [typeof(UploadProfilePictureCommand)] = (UndeclaredCategory.Self, "POST api/Files/profile-picture sets the login's own picture"),
                [typeof(GetUserNotificationsQuery)] = (UndeclaredCategory.Self, "GET api/UserNotifications reads the login's own settings"),
                [typeof(UpdateUserNotificationsCommand)] = (UndeclaredCategory.Self, "POST api/UserNotifications changes the login's own settings"),
                [typeof(CreateAutomationCommand)] = (UndeclaredCategory.Internal, AutomationsService),
                [typeof(RemoveAutomationCommand)] = (UndeclaredCategory.Internal, AutomationsService),
                [typeof(ToggleAutomationCommand)] = (UndeclaredCategory.Internal, AutomationsService),
                [typeof(GetAutomationsQuery)] = (UndeclaredCategory.Internal, AutomationsService),
                [typeof(GetAutomationTemplatesQuery)] = (UndeclaredCategory.Internal, AutomationsService),
            };

        private const string AutomationsService =
            "served by Harmony.Automations, which does not run the authorization step; authenticating that service is R-10";
    }
}
