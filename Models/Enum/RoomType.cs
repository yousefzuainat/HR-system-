namespace YousefZuaianatAPI.Models.Enum
{
    public enum RoomType
    {
        DepartmentChat = 1,        // Chat between employees in same department (deprecated)
        HRChat = 2,                // Chat between employee and HR
        CrossDepartmentChat = 3,   // Chat between employee and department head (after approval)
        AdminView = 4,             // Admin monitoring (read-only)
        DepartmentGroupChat = 5    // Group chat for all department members + head
    }
}
