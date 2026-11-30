namespace Harmony.Application.Authorization
{
    /// <summary>
    /// What a user may do on a board, from no access to Admin. The order of the values is the order of rights.
    /// </summary>
    public enum AccessLevel
    {
        None,
        PublicReader,
        Observer,
        Member,
        Admin
    }
}
