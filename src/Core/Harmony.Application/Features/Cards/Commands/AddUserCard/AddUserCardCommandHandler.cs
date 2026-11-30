using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using MediatR;
using Harmony.Domain.Entities;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Application.DTO;
using AutoMapper;
using Harmony.Application.Contracts.Messaging;
using Harmony.Shared.Utilities;
using Harmony.Application.Notifications.Email;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Notifications.SearchIndex;
using Harmony.Application.Constants;
using Harmony.Application.Notifications;
using Harmony.Domain.Enums;
using Harmony.Application.Configurations;
using Microsoft.Extensions.Options;
using Harmony.Application.DTO.Summaries;
using Harmony.Domain.Extensions;
using System.Text.Json;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;
using Harmony.Application.Contracts.Services.Caching;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;

namespace Harmony.Application.Features.Cards.Commands.AddUserCard
{
    public class AddUserCardCommandHandler : IRequestHandler<AddUserCardCommand, Result<AddUserCardResponse>>
    {
        private readonly IUserBoardRepository _userBoardRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserCardRepository _userCardRepository;
        private readonly ICardRepository _cardRepository;
        private readonly IUserService _userService;
        private readonly IMapper _mapper;
        private readonly IBoardService _boardService;
        private readonly INotificationsPublisher _notificationsPublisher;
        private readonly IOptions<AppEndpointConfiguration> _endpointsConfiguration;
        private readonly ICardSummaryService _cardSummaryService;
        private readonly IResourceAccessService _resourceAccessService;
        private readonly ICacheService _cacheService;
        private readonly IStringLocalizer<AddUserCardCommandHandler> _localizer;

        public AddUserCardCommandHandler(IUserBoardRepository userBoardRepository,
            ICurrentUserService currentUserService,
            IUserCardRepository userCardRepository,
            ICardRepository cardRepository,
            IUserService userService, IMapper mapper,
            IBoardService boardService,
            INotificationsPublisher notificationsPublisher,
            IOptions<AppEndpointConfiguration> endpointsConfiguration,
            ICardSummaryService cardSummaryService,
            IResourceAccessService resourceAccessService,
            ICacheService cacheService,
            IStringLocalizer<AddUserCardCommandHandler> localizer)
        {
            _userBoardRepository = userBoardRepository;
            _currentUserService = currentUserService;
            _userCardRepository = userCardRepository;
            _cardRepository = cardRepository;
            _userService = userService;
            _mapper = mapper;
            _boardService = boardService;
            _notificationsPublisher = notificationsPublisher;
            _endpointsConfiguration = endpointsConfiguration;
            _cardSummaryService = cardSummaryService;
            _resourceAccessService = resourceAccessService;
            _cacheService = cacheService;
            _localizer = localizer;
        }
        public async Task<Result<AddUserCardResponse>> Handle(AddUserCardCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId) && !_currentUserService.IsInternalCall)
            {
                return await Result<AddUserCardResponse>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            bool addToBoard;
            if (_currentUserService.IsInternalCall)
            {
                // An internal call behaves as before this feature: a user who is not on the board joins it (FR-215).
                addToBoard = await _userBoardRepository.GetUserBoard(request.BoardId, request.UserId) == null;
            }
            else
            {
                // Spec #27, FR-226: a user with an access level joins the card only; a workspace member without one joins
                // the board as Member too, but only when a board Admin adds them; nobody else is added.
                var added = await AccessFactsAsync(request.BoardId, request.UserId);
                var addedLevel = added is null ? AccessLevel.None : AccessLevels.Decide(added);
                if (addedLevel is AccessLevel.Admin or AccessLevel.Member or AccessLevel.Observer)
                {
                    addToBoard = false;
                }
                else if (added is not null && (added.IsWorkspaceMember || added.IsWorkspaceCreator))
                {
                    var caller = await AccessFactsAsync(request.BoardId, userId);
                    if (caller is null || AccessLevels.Decide(caller) != AccessLevel.Admin)
                    {
                        return await Result<AddUserCardResponse>.FailAsync(_localizer[AccessMessages.AskBoardAdmin], ResultCode.UnauthorisedAccess);
                    }

                    addToBoard = true;
                }
                else
                {
                    return await Result<AddUserCardResponse>.FailAsync(_localizer[AccessMessages.AskWorkspaceCreator], ResultCode.UnauthorisedAccess);
                }
            }

            var user = (await _userService.GetAsync(request.UserId)).Data;

            var userCard = await _userCardRepository.GetUserCard(request.CardId, request.UserId);

            if (userCard == null)
            {
                userCard = new UserCard()
                {
                    CardId = request.CardId,
                    UserId = request.UserId
                };

                if (addToBoard)
                {
                    var userBoard = new UserBoard()
                    {
                        UserId = request.UserId,
                        BoardId = request.BoardId,
                        Access = UserBoardAccess.Member
                    };

                    await _userBoardRepository.AddAsync(userBoard);
                }

                var dbResult = await _userCardRepository.CreateAsync(userCard);

                if (dbResult > 0)
                {
                    if (addToBoard)
                    {
                        // The board gained a member: its member list shows them on the next read (spec #27, FR-243).
                        await _cacheService.RemoveAsync(CacheKeys.BoardMembers(request.BoardId), cancellationToken);
                    }

                    await _cardSummaryService.UpdateCardSummary(request.BoardId, request.CardId,
                    (summary) =>
                    {
                        if (!summary.Members.Contains(request.UserId))
                        {
                            summary.Members.Add(request.UserId);
                        }
                    });

                    var result = new AddUserCardResponse(request.CardId, request.UserId)
                    {
                        FirstName = user.FirstName,
                        LastName = user.LastName
                    };

                    var member = _mapper.Map<CardMemberDto>(user);

                    // The board comes from its ID: a user with workspace-level access has no UserBoards row (FR-205).
                    var board = await _boardService.GetBoardInfo(request.BoardId);

                    var slug = StringUtilities.SlugifyString(board.Title.ToString());

                    var cardUrl = $"{_endpointsConfiguration.Value.FrontendUrl}/boards/{board.Id}/{slug}/{request.CardId}";

                    await _notificationsPublisher.PublishEmailNotificationAsync(new MemberAddedToCardNotification(request.BoardId, request.CardId, request.UserId, cardUrl));

                    var message = new CardMemberAddedMessage(request.BoardId, request.CardId, member);

                    await _notificationsPublisher.PublishMessageAsync(message,
                        NotificationType.CardMemberAdded, routingKey: BrokerConstants.RoutingKeys.SignalR);

                    var members = await _userCardRepository.GetCardMembers(request.CardId);

                    await _notificationsPublisher
                            .PublishSearchIndexNotificationAsync(new CardMembersUpdatedIndexNotification()
                            {
                                ObjectID = request.CardId.ToString(),
                                Members = members
                            }, board.IndexName);

                    return await Result<AddUserCardResponse>.SuccessAsync(result, _localizer["User added to card"]);
                }
            }

            return await Result<AddUserCardResponse>.FailAsync(_localizer["User is already a card's member"]);
        }

        /// <summary>The user's access facts for the board; for a retrospective board, for its parent board (FR-209).</summary>
        private async Task<BoardAccessFacts> AccessFactsAsync(Guid boardId, string userId)
        {
            var facts = await _resourceAccessService.GetBoardAccessAsync(boardId, userId);

            return facts?.ParentBoardId is { } parentBoardId
                ? await _resourceAccessService.GetBoardAccessAsync(parentBoardId, userId)
                : facts;
        }
    }
}
