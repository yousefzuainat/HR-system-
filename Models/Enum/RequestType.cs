namespace YousefZuaianatAPI.Models.Enum
{
    public enum RequestType
    {
        AnnualLeave = 0,    // إجازة سنوية
        Advance = 1,  // سلفة
        Overtime = 2, // عمل إضافي
        SickLeave = 3, // إجازة مرضية
        EarlyDeparture = 4, // مغادرة مبكرة
        UnpaidLeave = 5, // إجازة بدون راتب
        MaternityLeave = 6, // إجازة أمومة (70 يوم)
        PaternityLeave = 7, // إجازة أبوة (3 أيام)
        MarriageLeave = 8, // إجازة زواج
        BereavementLeave = 9, // إجازة وفاة
        PilgrimageLeave = 10 // إجازة حج
    }
}
