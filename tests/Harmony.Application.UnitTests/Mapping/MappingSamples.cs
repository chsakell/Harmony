using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Application.Responses;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// Mapping sources whose members all hold distinct non-default values (spec #46, FR-404).
    /// Nested objects come from the smaller <c>*Lite</c> samples, so a sample never builds a cycle by accident.
    /// </summary>
    public static class MappingSamples
    {
        public static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");

        public static DateTime D(int day) => new(2026, 3, day, 9, 30, 0, DateTimeKind.Utc);

        public static Workspace Workspace() => new()
        {
            Id = G(110),
            Name = "Workspace name",
            Description = "Workspace description",
            Boards = [Board()],
            UserId = "workspace-user",
            Users = [new() { UserId = "workspace-member" }],
            IsPublic = true,
            Status = WorkspaceStatus.Archived,
            DateCreated = D(20),
            DateUpdated = D(21),
        };

        public static Board Board() => new()
        {
            Id = G(10),
            Title = "Board title",
            Description = "Board description",
            UserId = "board-user",
            WorkspaceId = G(11),
            Visibility = BoardVisibility.Public,
            Lists = [ListLite()],
            Users = [new() { UserId = "u1" }, new() { UserId = "u2" }, new() { UserId = "u3" }],
            Labels = [Label()],
            IssueTypes = [IssueType()],
            Type = BoardType.Scrum,
            Key = "HAR",
            Sprints = [],
            RetrospectiveId = G(12),
            Retrospectives = [],
            DateCreated = D(22),
            DateUpdated = D(23),
        };

        public static BoardList BoardList() => new()
        {
            Id = G(2),
            Title = "List title",
            Board = BoardLite(),
            UserId = "list-user",
            BoardId = G(20),
            Position = 5,
            Cards = [CardLite()],
            Status = BoardListStatus.Archived,
            CardStatus = BoardListCardStatus.DONE,
            DateCreated = D(24),
            DateUpdated = D(25),
        };

        /// <summary>A card with every member set. Its counts differ: 3 items, 2 checked, 1 attachment, 4 comments, 5 children.</summary>
        public static Card Card() => new()
        {
            Id = G(1),
            Title = "Card title",
            Description = "Card description",
            UserId = "card-user",
            BoardList = BoardList(),
            BoardListId = G(2),
            Position = 3,
            Comments = [new(), new(), new(), new()],
            CheckLists = [CheckList()],
            Members = [UserCard()],
            Activities = [new() { Activity = "Created" }],
            Status = CardStatus.Backlog,
            Labels = [CardLabel()],
            StartDate = D(1),
            DueDate = D(2),
            DueDateReminderType = DueDateReminderType.OneHourBefore,
            ReminderDate = D(3),
            Attachments = [Attachment()],
            SerialNumber = 42,
            IssueType = IssueType(),
            IssueTypeId = G(40),
            SprintId = G(50),
            Sprint = Sprint(),
            StoryPoints = 8,
            DateCompleted = D(4),
            Children = [.. Enumerable.Range(0, 5).Select(i => ChildCard(G(200 + i)))],
            ParentCardId = G(9),
            Links = [Link()],
            DateCreated = D(5),
            DateUpdated = D(6),
        };

        public static CheckList CheckList() => new()
        {
            Id = G(80),
            Title = "Checklist title",
            CardId = G(1),
            UserId = "checklist-user",
            Items = [CheckListItem(), new() { Id = G(82), IsChecked = false }, new() { Id = G(83), IsChecked = true }],
            Position = 4,
            DateCreated = D(7),
            DateUpdated = D(8),
        };

        public static CheckListItem CheckListItem() => new()
        {
            Id = G(81),
            Description = "Item description",
            CheckListId = G(80),
            IsChecked = true,
            Position = 6,
            DueDate = D(9),
            DateCreated = D(10),
            DateUpdated = D(11),
        };

        public static Label Label() => new()
        {
            Id = G(30),
            Title = "Label title",
            Colour = "#123456",
            BoardId = G(31),
            Labels = [],
            DateCreated = D(12),
            DateUpdated = D(13),
        };

        public static CardLabel CardLabel() => new() { CardId = G(1), Label = Label(), LabelId = G(30) };

        public static Attachment Attachment() => new()
        {
            Id = G(90),
            FileName = "4f2a-report.pdf",
            OriginalFileName = "report.pdf",
            CardId = G(1),
            Type = AttachmentType.CardDocument,
            UserId = "attachment-user",
            DateCreated = D(14),
            DateUpdated = D(15),
        };

        public static UserCard UserCard() => new() { UserId = "member-user", CardId = G(1) };

        public static UserResponse UserResponse() => new()
        {
            Id = "user-id",
            UserName = "user.name",
            FirstName = "First",
            LastName = "Last",
            Email = "user@example.com",
            IsActive = false,
            EmailConfirmed = true,
            PhoneNumber = "+30 210 000 0000",
            ProfilePicture = "pictures/user.png",
        };

        public static UpdateListsPositionsCommand UpdateListsPositionsCommand() =>
            new(G(100), new Dictionary<Guid, short> { [G(101)] = 1, [G(102)] = 2 });

        public static IssueType IssueType() => new()
        {
            Id = G(40),
            Summary = "Issue type summary",
            Description = "Issue type description",
            Board = new Board { Id = G(41), Title = "Issue type board title", Type = BoardType.Kanban },
            BoardId = G(41),
            Cards = [],
            DateCreated = D(16),
        };

        public static Sprint Sprint() => new()
        {
            Id = G(50),
            Name = "Sprint name",
            Goal = "Sprint goal",
            Board = BoardLite(),
            BoardId = G(20),
            StartDate = D(17),
            EndDate = D(18),
            Status = SprintStatus.Active,
            Cards = [],
            Retrospective = Retrospective(),
            DateCreated = D(19),
        };

        public static Retrospective Retrospective() => new()
        {
            Id = G(70),
            Name = "Retrospective name",
            UserId = "retro-user",
            BoardId = G(71),
            ParentBoardId = G(72),
            SprintId = G(50),
            Type = RetrospectiveType.Start_Stop_Continue,
            MaxVotesPerUser = 7,
            HideVoteCount = true,
            HideCardsInitially = true,
            DisableVotingInitially = true,
            ShowCardsAuthor = true,
            DateCreated = D(26),
        };

        public static Link Link() => new()
        {
            Id = G(60),
            SourceCardId = G(61),
            SourceCard = new Card { Id = G(61), Title = "Source card title", SerialNumber = 61 },
            TargetCardId = G(62),
            UserId = "link-user",
            Type = LinkType.Blocks,
            DateCreated = D(27),
            DateUpdated = D(28),
        };

        /// <summary>A board without lists, for the places where a board is nested.</summary>
        public static Board BoardLite() => new()
        {
            Id = G(20),
            Title = "List board title",
            Description = "List board description",
            UserId = "list-board-user",
            WorkspaceId = G(21),
            Visibility = BoardVisibility.Workspace,
            Lists = [],
            Type = BoardType.Scrum,
            Key = "LST",
        };

        /// <summary>A list with one card, for the places where a list is nested in a board.</summary>
        public static BoardList ListLite() => new()
        {
            Id = G(3),
            Title = "Lite list title",
            BoardId = G(10),
            Position = 2,
            Cards = [CardLite()],
            Status = BoardListStatus.Active,
            CardStatus = BoardListCardStatus.IN_PROGRESS,
        };

        /// <summary>A card with one checked item, for the places where a card is nested in a list.</summary>
        public static Card CardLite() => new()
        {
            Id = G(22),
            Title = "Lite card title",
            CheckLists = [new() { Items = [new() { IsChecked = true }] }],
            Labels = [],
            Members = [],
            Links = [],
            Attachments = [],
            Comments = [],
            Children = [],
        };

        private static Card ChildCard(Guid id) => new() { Id = id, Title = "Child card", ParentCardId = G(1) };
    }
}
