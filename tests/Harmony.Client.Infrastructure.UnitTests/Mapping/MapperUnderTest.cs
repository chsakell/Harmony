using AutoMapper;
using Harmony.Application.DTO;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Responses;
using Harmony.Client.Infrastructure.Mappings;
using Harmony.Client.Infrastructure.Models.Account;
using Harmony.Client.Infrastructure.Models.Board;

namespace Harmony.Client.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The only place a client mapping test touches the mapper (spec #46, FR-404). It calls AutoMapper, configured with
    /// the client profile, until R-14 switches this file to the Mapperly methods.
    /// </summary>
    public static class MapperUnderTest
    {
        private static readonly IMapper Mapper =
            new MapperConfiguration(config => config.AddProfile<ClientProfile>()).CreateMapper();

        public static EditableCardModel ToEditableCardModel(LoadCardResponse card) => Mapper.Map<EditableCardModel>(card);

        public static EditableBoardListModel ToEditableBoardListModel(BoardListDto list) =>
            Mapper.Map<EditableBoardListModel>(list);

        public static EditableCheckListModel ToEditableCheckListModel(CheckListDto checkList) =>
            Mapper.Map<EditableCheckListModel>(checkList);

        public static EditableCheckListItemModel ToEditableCheckListItemModel(CheckListItemDto item) =>
            Mapper.Map<EditableCheckListItemModel>(item);

        public static UserModel ToUserModel(UserResponse user) => Mapper.Map<UserModel>(user);
    }
}
