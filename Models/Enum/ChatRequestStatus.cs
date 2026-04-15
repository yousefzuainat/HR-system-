namespace YousefZuaianatAPI.Models.Enum
{
    public enum ChatRequestStatus
    {
        Pending = 1,     // Waiting for approvals
        Approved = 2,    // Both approvals received, chat room created
        Rejected = 3,    // At least one rejection
        Expired = 4      // Request timed out
    }
}
