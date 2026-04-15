using System.ComponentModel.DataAnnotations;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Models
{
    public class ChatRequest
    {
        public Guid Id { get; set; }

        // Employee making the request
        [Required]
        public int RequesterId { get; set; }
        public User Requester { get; set; }

        // Target Department Head they want to chat with
        [Required]
        public int TargetDepartmentHeadId { get; set; }
        public User TargetDepartmentHead { get; set; }

        // Requester's own Department Head (must approve first)
        [Required]
        public int RequesterDepartmentHeadId { get; set; }
        public User RequesterDepartmentHead { get; set; }

        // Approval statuses
        public ApprovalStatus RequesterDeptHeadApproval { get; set; } = ApprovalStatus.Pending;
        public ApprovalStatus TargetDeptHeadApproval { get; set; } = ApprovalStatus.Pending;

        // Overall request status
        public ChatRequestStatus Status { get; set; } = ChatRequestStatus.Pending;

        // Created chat room (if approved)
        public Guid? ChatRoomId { get; set; }
        public ChatRoom? ChatRoom { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ResolvedAt { get; set; }
    }
}
