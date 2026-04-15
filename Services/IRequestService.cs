namespace YousefZuaianatAPI.Services
{
    public interface IRequestService
    {
        Task<RequestResult> ProcessRequestChange(int requestId, bool isApproved, string? rejectionReason, int approverId, string approverRole);
    }

    public class RequestResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }
}
