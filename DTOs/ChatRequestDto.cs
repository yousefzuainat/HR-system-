namespace YousefZuaianatAPI.DTOs
{
    public class ChatRequestDto
    {
        public Guid Id { get; set; }
        public int RequesterId { get; set; }
        public string RequesterName { get; set; }
        public int TargetDepartmentHeadId { get; set; }
        public string TargetDepartmentHeadName { get; set; }
        public int RequesterDepartmentHeadId { get; set; }
        public string RequesterDepartmentHeadName { get; set; }
        public string RequesterDeptHeadApproval { get; set; }
        public string TargetDeptHeadApproval { get; set; }
        public string Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? ChatRoomId { get; set; }
    }
}
