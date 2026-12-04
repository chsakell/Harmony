using System.Collections;
using Shouldly;
using Xunit;
using static Harmony.Application.UnitTests.Mapping.MappingSamples;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// The 21 destination members that no source member fills (spec #46, FR-407). Each keeps the value a new
    /// instance of its type has, even when every source member is set. This list replaces AutoMapper's
    /// unmapped-member baseline; the mapper declares exactly these members as not mapped (FR-408).
    /// </summary>
    [Trait("Requirement", "FR-407")]
    public class UnmappedMemberTests
    {
        private static readonly Dictionary<string, Func<object>> Mappings = new()
        {
            ["Board -> GetBoardResponse"] = () => MapperUnderTest.ToGetBoardResponse(Board()),
            ["BoardList -> BoardListDto"] = () => MapperUnderTest.ToBoardListDto(BoardList()),
            ["Card -> CardDto"] = () => MapperUnderTest.ToCardDto(Card()),
            ["Card -> LoadCardResponse"] = () => MapperUnderTest.ToLoadCardResponse(Card()),
            ["Label -> LabelDto"] = () => MapperUnderTest.ToLabelDto(Label()),
            ["CardLabel -> LabelDto"] = () => MapperUnderTest.ToLabelDto(CardLabel()),
            ["UserCard -> CardMemberDto"] = () => MapperUnderTest.ToCardMemberDto(UserCard()),
            ["Link -> LinkDetailsDto"] = () => MapperUnderTest.ToLinkDetailsDto(Link()),
        };

        public static readonly TheoryData<string, string> BaselineMembers = new()
        {
            { "Board -> GetBoardResponse", "ActiveSprints" },
            { "Board -> GetBoardResponse", "SelectedSprint" },
            { "BoardList -> BoardListDto", "TitleEditing" },
            { "Card -> CardDto", "BoardKey" },
            { "Card -> CardDto", "IsUpdating" },
            { "Card -> CardDto", "Hidden" },
            { "Card -> LoadCardResponse", "IssueTypes" },
            { "Card -> LoadCardResponse", "BoardLists" },
            { "Label -> LabelDto", "IsChecked" },
            { "CardLabel -> LabelDto", "Id" },
            { "CardLabel -> LabelDto", "Colour" },
            { "CardLabel -> LabelDto", "IsChecked" },
            { "UserCard -> CardMemberDto", "FirstName" },
            { "UserCard -> CardMemberDto", "LastName" },
            { "UserCard -> CardMemberDto", "UserName" },
            { "UserCard -> CardMemberDto", "ProfilePicture" },
            { "Link -> LinkDetailsDto", "SourceCardBoard" },
            { "Link -> LinkDetailsDto", "SourceCardSerialKey" },
            { "Link -> LinkDetailsDto", "TargetCardBoard" },
            { "Link -> LinkDetailsDto", "TargetCardTitle" },
            { "Link -> LinkDetailsDto", "TargetCardSerialKey" },
        };

        [Theory]
        [MemberData(nameof(BaselineMembers))]
        public void Map_SourceFullyFilled_BaselineMemberKeepsDefault(string typeMap, string member)
        {
            var destination = Mappings[typeMap]();
            var property = destination.GetType().GetProperty(member).ShouldNotBeNull($"{typeMap} has no member {member}");
            var fresh = Activator.CreateInstance(destination.GetType()).ShouldNotBeNull();

            var actual = property.GetValue(destination);
            var expected = property.GetValue(fresh);

            if (expected is IEnumerable expectedItems and not string)
            {
                actual.ShouldBeAssignableTo<IEnumerable>().ShouldNotBeNull().Cast<object>()
                    .ShouldBe(expectedItems.Cast<object>());
            }
            else
            {
                actual.ShouldBe(expected);
            }
        }

        [Fact]
        public void BaselineMembers_Count_IsTwentyOne()
        {
            BaselineMembers.Count.ShouldBe(21);
        }
    }
}
