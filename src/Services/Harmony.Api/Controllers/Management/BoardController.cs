using Harmony.Application.Features.Boards.Commands.AddUserBoard;
using Harmony.Application.Features.Boards.Commands.Create;
using Harmony.Application.Features.Boards.Commands.CreateSprint;
using Harmony.Application.Features.Boards.Commands.RemoveUserBoard;
using Harmony.Application.Features.Boards.Commands.UpdateUserBoardAccess;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Boards.Queries.GetArchivedItems;
using Harmony.Application.Features.Boards.Queries.GetBoardInfo;
using Harmony.Application.Features.Boards.Queries.GetBoardUsers;
using Harmony.Application.Features.Boards.Queries.GetSprints;
using Harmony.Application.Features.Boards.Queries.GetSprintsSummary;
using Harmony.Application.Features.Boards.Queries.GetUserBoards;
using Harmony.Application.Features.Boards.Queries.GetWorkItems;
using Harmony.Application.Features.Boards.Queries.SearchBoardUsers;
using Harmony.Application.Features.Cards.Commands.MoveToBacklog;
using Harmony.Application.Features.Cards.Commands.MoveToSprint;
using Harmony.Application.Features.Cards.Commands.ReactivateCards;
using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Features.Lists.Queries.LoadBoardList;
using Harmony.Application.Features.Workspaces.Queries.GetBacklog;
using Harmony.Application.Features.Workspaces.Queries.GetIssueTypes;
using Harmony.Application.Features.Workspaces.Queries.GetSprints;
using Harmony.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Harmony.Api.Controllers.Management
{
    /// <summary>
    /// Controller for Board operations
    /// </summary>
    public class BoardController : BaseApiController<BoardController>
    {
        [HttpPost]
        public async Task<IActionResult> Post(CreateBoardCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpPost("{id:guid}/load")]
        public async Task<IActionResult> LoadBoard(Guid id, [FromBody] GetBoardQuery query)
        {
            query.BoardId = id;
            return Ok(await _mediator.Send(query));
        }

        [HttpGet("{id:guid}/info")]
        public async Task<IActionResult> GetInfo(Guid id)
        {
            return Ok(await _mediator.Send(new GetBoardInfoQuery(id)));
        }

        [HttpGet("{id:guid}/members")]
        public async Task<IActionResult> GetMembers(Guid id)
        {
            return Ok(await _mediator.Send(new GetBoardUsersQuery(id)));
        }

        [HttpGet("{id:guid}/members/search")]
        public async Task<IActionResult> SearchMembers(Guid id, string term)
        {
            return Ok(await _mediator.Send(new SearchBoardUsersQuery(id, term)));
        }

        [HttpPost("{id:guid}/members")]
        public async Task<IActionResult> AddUserToBoard(Guid id, AddUserBoardCommand command)
        {
            command.BoardId = id;
            return Ok(await _mediator.Send(command));
        }

        [HttpDelete("{id:guid}/members/{userId}")]
        public async Task<IActionResult> RemoveMember(Guid id, string userId)
        {
            var command = new RemoveUserBoardCommand(id, userId)
            {

            };

            return Ok(await _mediator.Send(command));
        }

        [HttpPut("{id:guid}/members/{userId}/status")]
        public async Task<IActionResult> UpdateStatus(Guid id, string userId, UpdateUserBoardAccessCommand command)
        {
            command.BoardId = id;
            command.UserId = userId;
            return Ok(await _mediator.Send(command));
        }

        [HttpPut("{id:guid}/positions")]
        public async Task<IActionResult> UpdateBoardListsPositions(Guid id, UpdateListsPositionsCommand command)
        {
            command.BoardId = id;
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("{id:guid}/lists/{listId:guid}")]
        public async Task<IActionResult> LoadBoardListCards(Guid id, Guid listId, [FromQuery] LoadBoardListQuery query)
        {
            query.BoardId = id;
            query.BoardListId = listId;
            return Ok(await _mediator.Send(query));
        }

        [HttpGet("{id:guid}/backlog")]
        public async Task<IActionResult> GetBacklog(Guid id, int pageNumber, int pageSize,
            string searchTerm = null, string orderBy = null)
        {
            return Ok(await _mediator.Send(new
                GetBacklogQuery(id, pageNumber, pageSize, searchTerm, orderBy)));
        }

        [HttpGet("{id:guid}/archived-items")]
        public async Task<IActionResult> ArchivedItems(Guid id, int pageNumber, int pageSize,
            string searchTerm = null, string orderBy = null)
        {
            return Ok(await _mediator.Send(new
                GetArchivedItemsQuery(id, pageNumber, pageSize, searchTerm, orderBy)));
        }

        [HttpGet("{boardId:guid}/work-items")]
        public async Task<IActionResult> WorkItems(Guid boardId, [FromQuery] GetWorkItemsQuery query)
        {
            query.BoardId = boardId;
            return Ok(await _mediator.Send(query));
        }

        [HttpGet("{id:guid}/issuetypes")]
        public async Task<IActionResult> GetIssueTypes(Guid id)
        {
            return Ok(await _mediator.Send(new GetIssueTypesQuery(id)));
        }

        [HttpGet("{id:guid}/sprints/{sprintId:guid}/cards/pending")]
        public async Task<IActionResult> GetPendingItems(Guid id, Guid sprintId)
        {
            return Ok(await _mediator.Send(new GetPendingSprintCardsQuery(id, sprintId)));
        }

        [HttpGet("{id:guid}/sprints")]
        public async Task<IActionResult> GetSprints(Guid id, int pageNumber, int pageSize,
            string searchTerm = null, string orderBy = null,
            bool idle = true, bool active = true, bool completed = true)
        {
            var sprintQuery = new
                GetSprintsQuery(id, pageNumber, pageSize, searchTerm, orderBy);

            var statuses = new List<SprintStatus>();

            if (idle)
            {
                statuses.Add(SprintStatus.Idle);
            }
            if (active)
            {
                statuses.Add(SprintStatus.Active);
            }
            if (completed)
            {
                statuses.Add(SprintStatus.Completed);
            }

            sprintQuery.Statuses = statuses;

            return Ok(await _mediator.Send(sprintQuery));
        }

        [HttpGet("{id:guid}/sprints/details")]
        public async Task<IActionResult> GetSprintsDetails(Guid id, int pageNumber, int pageSize,
            string searchTerm = null, string orderBy = null,
            SprintStatus? status = null)
        {
            var sprintQuery = new
                GetSprintsSummaryQuery(id, pageNumber, pageSize, searchTerm, orderBy);

            sprintQuery.Status = status;

            return Ok(await _mediator.Send(sprintQuery));
        }

        [HttpPost("{id:guid}/sprints")]
        public async Task<IActionResult> CreateSprint(Guid id, CreateEditSprintCommand command)
        {
            command.BoardId = id;
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("{id:guid}/boardlists")]
        public async Task<IActionResult> GetBoardLists(Guid id)
        {
            return Ok(await _mediator.Send(new GetBoardListsQuery(id)));
        }

        [HttpPut("{id:guid}/movecardstosprint")]
        public async Task<IActionResult> MoveCardsToSprint(Guid id, MoveToSprintCommand request)
        {
            request.BoardId = id;
            return Ok(await _mediator.Send(request));
        }

        [HttpPut("{id:guid}/reactivatecards")]
        public async Task<IActionResult> ReactivateCards(Guid id, ReactivateCardsCommand request)
        {
            request.BoardId = id;
            return Ok(await _mediator.Send(request));
        }

        [HttpPut("{id:guid}/movecardstobacklog")]
        public async Task<IActionResult> MoveCardsToBacklog(Guid id, MoveToBacklogCommand request)
        {
            request.BoardId = id;
            return Ok(await _mediator.Send(request));
        }

        [HttpGet("userboards")]
        [Authorize]
        public async Task<IActionResult> GetBoardsForUser()
        {
            return Ok(await _mediator.Send(new GetUserBoardsQuery()));
        }
    }
}
