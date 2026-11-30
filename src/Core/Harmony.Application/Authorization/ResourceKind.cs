namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The kind of resource a declared ID names: a workspace, a board or one of a board's items.
    /// </summary>
    public enum ResourceKind
    {
        Workspace,
        Board,
        List,
        Card,
        CheckList,
        CheckListItem,
        Comment,
        Attachment,
        Link,
        Label,
        IssueType,
        Sprint
    }
}
