using Harmony.Application.DTO;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Responses;
using Harmony.Client.Infrastructure.Mappings;
using Harmony.Client.Infrastructure.Models.Account;
using Harmony.Client.Infrastructure.Models.Board;

namespace Harmony.Client.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The only place a client mapping test touches the mapper (spec #46, FR-404). It called AutoMapper until R-14
    /// switched it to <see cref="ClientMapper"/>; no test body or expected value changed with it.
    /// </summary>
    public static class MapperUnderTest
    {
        public static EditableCardModel ToEditableCardModel(LoadCardResponse card) => ClientMapper.ToEditableCardModel(card);

        public static EditableBoardListModel ToEditableBoardListModel(BoardListDto list) =>
            ClientMapper.ToEditableBoardListModel(list);

        public static EditableCheckListModel ToEditableCheckListModel(CheckListDto checkList) =>
            ClientMapper.ToEditableCheckListModel(checkList);

        public static EditableCheckListItemModel ToEditableCheckListItemModel(CheckListItemDto item) =>
            ClientMapper.ToEditableCheckListItemModel(item);

        public static UserModel ToUserModel(UserResponse user) => ClientMapper.ToUserModel(user);
    }
}
