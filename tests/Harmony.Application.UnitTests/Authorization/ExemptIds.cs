using Harmony.Application.Features.Cards.Queries.SearchCards;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Lists.Queries.LoadBoardList;
using Harmony.Application.Features.Search.Commands.AdvancedSearch;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// ID members that a declared request leaves out on purpose, each with its reason (plan #27, <i>Per-request
    /// declarations</i>, column "Not declared"). <see cref="RequestDeclarationTests.EveryIdProperty_IsDeclaredOrExempt"/>
    /// accepts nothing else. Add an entry only with a reason a reviewer can check.
    /// </summary>
    internal static class ExemptIds
    {
        /// <summary>Member names that are never a workspace, board or board item, on any request.</summary>
        public static readonly IReadOnlyDictionary<string, string> Everywhere = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["UserId"] = "a user, not a resource",
            ["UpdateId"] = "a SignalR correlation ID chosen by the client, not a resource",
        };

        /// <summary>One request type's members, by the path that violations name (for example <c>IssueType.Id</c>).</summary>
        public static readonly IReadOnlyDictionary<(Type Type, string Member), string> PerRequest =
            new Dictionary<(Type Type, string Member), string>
            {
                [(typeof(GetBoardQuery), nameof(GetBoardQuery.SprintId))] = BoardFilter,
                [(typeof(GetBoardQuery), nameof(GetBoardQuery.IssueTypeIds))] = BoardFilter,
                [(typeof(GetBoardQuery), nameof(GetBoardQuery.ListIds))] = BoardFilter,
                [(typeof(LoadBoardListQuery), nameof(LoadBoardListQuery.BoardListId))] = BoardFilter,
                [(typeof(LoadBoardListQuery), nameof(LoadBoardListQuery.SprintId))] = BoardFilter,
                [(typeof(SearchCardsQuery), nameof(SearchCardsQuery.SkipCardId))] = "only excludes a card from the results",
                [(typeof(AdvancedSearchCommand), nameof(AdvancedSearchCommand.ListId))] =
                    "a filter; results are limited to visible boards (FR-210), and the client keeps a stale list when the board changes",
            };

        /// <summary>
        /// A filter that the query already limits to the declared board (CardItemFilterSpecification). The client keeps the
        /// previous board's filters when the board page is reused for another board (Board.razor.cs), so declaring them
        /// would lock users out.
        /// </summary>
        private const string BoardFilter = "a filter that the query limits to the declared board; the client may keep another board's filter";
    }
}
