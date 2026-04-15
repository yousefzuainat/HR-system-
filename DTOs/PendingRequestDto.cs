using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.DTOs
{
    public class PendingRequestDto
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string UserName { get; set; }
        public string? Description { get; set; }
        public decimal? Amount { get; set; }
        public RequestType RequestType { get; set; }
        public RequestStatus Status { get; set; }
        public DateTime SubmittedAt { get; set; }
        public DateTime? StartDate { get; set; } // Added
        public DateTime? EndDate { get; set; }   // Added
    }
}
