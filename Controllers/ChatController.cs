using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;
using YousefZuaianatAPI.Services;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ChatController : BaseApiController
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public ChatController(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        #region Chat Rooms & Messages
// ...
        [HttpPost("SendMessage")]
        public async Task<IActionResult> SendMessage([FromBody] SendMessageDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            // Find or create chat room
            var room = await _context.ChatRooms
                .Include(r => r.Participants)
                .FirstOrDefaultAsync(r => r.Id == dto.ChatRoomId);

            Guid roomId;

            if (room == null)
            {
                // Logic to create room if not exists (simplified for now, assuming room exists or ID handled)
                // For direct messages, usually check if room exists between these two users
                return BadRequest("Chat room not found."); 
            }
            else
            {
                roomId = room.Id;
            }

            var message = new ChatMessage
            {
                ChatRoomId = roomId,
                SenderId = userId.Value,
                MessageText = dto.MessageText,
                SentAt = DateTime.UtcNow,
                IsRead = false
            };

            _context.ChatMessages.Add(message);
            room.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var messageDto = new ChatMessageDto
            {
                Id = message.Id,
                ChatRoomId = message.ChatRoomId,
                SenderId = message.SenderId,
                SenderName = (await _context.Users.FindAsync(message.SenderId))?.Name ?? "Unknown",
                MessageText = message.MessageText,
                SentAt = message.SentAt,
                IsRead = message.IsRead
            };

            // Notify other participants
            try
            {
                var otherParticipants = await _context.ChatParticipants
                    .Where(p => p.ChatRoomId == roomId && p.UserId != userId.Value)
                    .ToListAsync();

                Console.WriteLine($"Found {otherParticipants.Count} other participants to notify."); // DEBUG LOG
                
                foreach (var p in otherParticipants)
                {
                    Console.WriteLine($"Notifying Chat Participant: ID {p.UserId}"); // DEBUG LOG
                    await _notificationService.CreateNotification(
                        p.UserId,
                        "رسالة جديدة",
                        $"{messageDto.SenderName}: {messageDto.MessageText}",
                        "Chat",
                        roomId.ToString());
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Notification Error: {ex.Message}");
            }

            return Ok(messageDto);
        }

        /// <summary>
        /// Get all chat rooms for the current user
        /// </summary>
        [HttpGet("Rooms")]
        public async Task<IActionResult> GetChatRooms()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return NotFound("User not found.");

            // DEBUG: Log user information
            Console.WriteLine($"[CHAT DEBUG] User: {user.Name}, Role: {user.Role}, Is Admin: {user.Role == Role.admin}");

            List<ChatRoom> rooms;
            
            // Admin sees all chat rooms FROM THEIR COMPANY ONLY
            if (user.Role == Role.admin)
            {
                // Admin sees:
                // 1. All one-on-one chats from their company (where participants are from admin's company)
                // 2. All department group chats from their company (where department's manager belongs to admin's company)
                rooms = await _context.ChatRooms
                    .Include(r => r.Participants)
                        .ThenInclude(p => p.User)
                    .Include(r => r.Department)
                        .ThenInclude(d => d.Manager)
                    .Include(r => r.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .Where(r => 
                        // Include all rooms where at least one participant is from admin's company
                        r.Participants.Any(p => p.User.CompanyId == user.CompanyId) ||
                        // OR include department group chats where department's manager belongs to admin's company
                        (r.RoomType == RoomType.DepartmentGroupChat && r.Department != null && r.Department.Manager != null && r.Department.Manager.CompanyId == user.CompanyId)
                    )
                    .ToListAsync();
                    
                Console.WriteLine($"[CHAT DEBUG] Admin path: Fetched {rooms.Count} rooms for CompanyId={user.CompanyId}");
            }
            else
            {
                // Regular users see only rooms they participate in
                var roomIds = await _context.ChatParticipants
                    .Where(cp => cp.UserId == userId.Value)
                    .Select(cp => cp.ChatRoomId)
                    .ToListAsync();

                rooms = await _context.ChatRooms
                    .Where(r => roomIds.Contains(r.Id))
                    .Include(r => r.Participants)
                        .ThenInclude(p => p.User)
                    .Include(r => r.Department)
                    .Include(r => r.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .ToListAsync();
                    
                Console.WriteLine($"[CHAT DEBUG] Regular user path: Fetched {rooms.Count} rooms from {roomIds.Count} participant entries");
            }

            var roomDtos = new List<ChatRoomDto>();

            foreach (var room in rooms)
            {
                string displayName;
                int? otherParticipantId = null;

                // Determine display name based on room type
                if (room.RoomType == RoomType.DepartmentGroupChat)
                {
                    // Group Chat: Show department name
                    displayName = room.Department != null 
                        ? $"مجموعة {room.Department.Name}" 
                        : (room.Name ?? "مجموعة");
                }
                else
                {
                    // 1-on-1 Chat: Show both participant names
                    var participants = room.Participants.Take(2).ToList();
                    
                    if (participants.Count == 2)
                    {
                        displayName = $"{participants[0].User?.Name ?? "Unknown"} ↔ {participants[1].User?.Name ?? "Unknown"}";
                        
                        // For non-admin, set otherParticipantId
                        if (user.Role != Role.admin)
                        {
                            otherParticipantId = participants.FirstOrDefault(p => p.UserId != userId.Value)?.UserId;
                        }
                    }
                    else if (participants.Count == 1)
                    {
                        displayName = participants[0].User?.Name ?? "Unknown";
                        otherParticipantId = participants[0].UserId;
                    }
                    else
                    {
                        displayName = "محادثة";
                    }
                }

                // Get unread message count
                var unreadCount = await _context.ChatMessages
                    .Where(m => m.ChatRoomId == room.Id &&
                               m.SenderId != userId.Value &&
                               !m.IsRead)
                    .CountAsync();

                var lastMessage = room.Messages.FirstOrDefault();

                roomDtos.Add(new ChatRoomDto
                {
                    Id = room.Id,
                    RoomType = room.RoomType.ToString(),
                    IsLocked = room.IsLocked,
                    OtherParticipantName = displayName,
                    OtherParticipantId = otherParticipantId,
                    CreatedAt = room.CreatedAt,
                    LastMessageAt = lastMessage?.SentAt,
                    LastMessageText = lastMessage?.MessageText,
                    UnreadCount = unreadCount
                });
            }

            return Ok(roomDtos.OrderByDescending(r => r.LastMessageAt ?? r.CreatedAt));
        }

        /// <summary>
        /// Get messages in a specific chat room
        /// </summary>
        [HttpGet("Room/{roomId}/Messages")]
        public async Task<IActionResult> GetMessages(Guid roomId, [FromQuery] int skip = 0, [FromQuery] int take = 50)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            // Admins can read any chat room for monitoring purposes
            bool isAdmin = user.Role == Role.admin;

            if (!isAdmin)
            {
                // Non-admins must be participants
                var isParticipant = await _context.ChatParticipants
                    .AnyAsync(cp => cp.ChatRoomId == roomId && cp.UserId == userId.Value);

                if (!isParticipant)
                    return Forbid("You are not a participant in this chat room.");
            }

            var messages = await _context.ChatMessages
                .Where(m => m.ChatRoomId == roomId)
                .OrderByDescending(m => m.SentAt)
                .Skip(skip)
                .Take(take)
                .Include(m => m.Sender)
                .ToListAsync();

            // Mark messages as read (only for non-admin participants)
            if (!isAdmin)
            {
                var unreadMessages = messages.Where(m => m.SenderId != userId.Value && !m.IsRead).ToList();
                foreach (var msg in unreadMessages)
                {
                    msg.IsRead = true;
                }
                if (unreadMessages.Any())
                {
                    await _context.SaveChangesAsync();
                }
            }

            var messageDtos = messages.Select(m => new ChatMessageDto
            {
                Id = m.Id,
                ChatRoomId = m.ChatRoomId,
                SenderId = m.SenderId,
                SenderName = m.Sender.Name,
                MessageText = m.MessageText,
                SentAt = m.SentAt,
                IsRead = m.IsRead
            }).ToList();

            return Ok(messageDtos);
        }

        /// <summary>
        /// Send a message in a chat room
        /// </summary>
        [HttpPost("Room/{roomId}/Message")]
        public async Task<IActionResult> SendMessage(Guid roomId, [FromBody] SendMessageDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            // Verify user is a participant
            var participant = await _context.ChatParticipants
                .FirstOrDefaultAsync(cp => cp.ChatRoomId == roomId && cp.UserId == userId.Value);

            if (participant == null)
                return Forbid("You are not a participant in this chat room.");

            // Check if user is Observer (Admin - cannot send messages)
            if (participant.Role == ParticipantRole.Observer)
                return Forbid("Observers cannot send messages.");

            // Check if room is locked
            var room = await _context.ChatRooms.FindAsync(roomId);
            if (room == null)
                return NotFound("Chat room not found.");

            if (room.IsLocked)
                return BadRequest("This chat room is locked. Cannot send messages.");

            var message = new ChatMessage
            {
                Id = Guid.NewGuid(),
                ChatRoomId = roomId,
                SenderId = userId.Value,
                MessageText = dto.MessageText.Trim(),
                SentAt = DateTime.UtcNow,
                IsRead = false
            };

            _context.ChatMessages.Add(message);
            room.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var messageDto = new ChatMessageDto
            {
                Id = message.Id,
                ChatRoomId = message.ChatRoomId,
                SenderId = message.SenderId,
                SenderName = (await _context.Users.FindAsync(message.SenderId))?.Name ?? "Unknown",
                MessageText = message.MessageText,
                SentAt = message.SentAt,
                IsRead = message.IsRead
            };

            return Ok(messageDto);
        }

        /// <summary>
        /// Lock a chat room (Department Head only)
        /// </summary>
        [HttpPost("Room/{roomId}/Lock")]
        public async Task<IActionResult> LockRoom(Guid roomId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.DepartmentManager)
                return Forbid("Only Department Heads can lock chat rooms.");

            var room = await _context.ChatRooms.FindAsync(roomId);
            if (room == null) return NotFound("Chat room not found.");

            // Verify user is a participant
            var isParticipant = await _context.ChatParticipants
                .AnyAsync(cp => cp.ChatRoomId == roomId && cp.UserId == userId.Value);

            if (!isParticipant)
                return Forbid("You can only lock chat rooms you are part of.");

            room.IsLocked = true;
            room.LockedById = userId.Value;
            room.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Chat room locked successfully." });
        }

        /// <summary>
        /// Unlock a chat room (Department Head only)
        /// </summary>
        [HttpPost("Room/{roomId}/Unlock")]
        public async Task<IActionResult> UnlockRoom(Guid roomId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.DepartmentManager)
                return Forbid("Only Department Heads can unlock chat rooms.");

            var room = await _context.ChatRooms.FindAsync(roomId);
            if (room == null) return NotFound("Chat room not found.");

            // Verify user is the one who locked it or is a participant
            var isParticipant = await _context.ChatParticipants
                .AnyAsync(cp => cp.ChatRoomId == roomId && cp.UserId == userId.Value);

            if (!isParticipant)
                return Forbid("You can only unlock chat rooms you are part of.");

            room.IsLocked = false;
            room.LockedById = null;
            room.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Chat room unlocked successfully." });
        }

        #endregion

        #region Department Group Chat

        /// <summary>
        /// Get or create the department group chat (all employees + department head)
        /// </summary>
        [HttpGet("DepartmentGroupChat")]
        public async Task<IActionResult> GetDepartmentGroupChat()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return NotFound("User not found.");

            // If user is HR, create or return a group chat for all HR users
            if (user.Role == Role.HR)
            {
                // Check if HR group chat already exists (using a special identifier, e.g., DepartmentId = null and a specific name)
                var existingHRRoom = await _context.ChatRooms
                    .Include(r => r.Participants)
                    .FirstOrDefaultAsync(r => r.RoomType == RoomType.DepartmentGroupChat && r.Name == "HR Group");

                if (existingHRRoom != null)
                {
                    // Ensure current HR user is a participant
                    var isParticipant = existingHRRoom.Participants.Any(p => p.UserId == userId.Value);
                    if (!isParticipant)
                    {
                        _context.ChatParticipants.Add(new ChatParticipant
                        {
                            Id = Guid.NewGuid(),
                            ChatRoomId = existingHRRoom.Id,
                            UserId = userId.Value,
                            Role = ParticipantRole.Participant,
                            JoinedAt = DateTime.UtcNow
                        });
                        await _context.SaveChangesAsync();
                    }

                    return Ok(new
                    {
                        ChatRoomId = existingHRRoom.Id,
                        RoomName = "مجموعة HR",
                        IsLocked = existingHRRoom.IsLocked,
                        ParticipantCount = existingHRRoom.Participants.Count
                    });
                }

                // Create new HR group chat
                var hrUsers = await _context.Users
                    .Where(u => u.Role == Role.HR)
                    .ToListAsync();

                var hrChatRoom = new ChatRoom
                {
                    Id = Guid.NewGuid(),
                    RoomType = RoomType.DepartmentGroupChat,
                    Name = "HR Group",
                    IsLocked = false,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.ChatRooms.Add(hrChatRoom);

                foreach (var hr in hrUsers)
                {
                    _context.ChatParticipants.Add(new ChatParticipant
                    {
                        Id = Guid.NewGuid(),
                        ChatRoomId = hrChatRoom.Id,
                        UserId = hr.Id,
                        Role = ParticipantRole.Participant,
                        JoinedAt = DateTime.UtcNow
                    });
                }

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    ChatRoomId = hrChatRoom.Id,
                    RoomName = "مجموعة HR",
                    IsLocked = false,
                    ParticipantCount = hrUsers.Count
                });
            }

            // Existing logic for regular department group chat
            if (user.DepartmentId == null)
                return BadRequest("You are not assigned to any department.");

            // Check if department group chat already exists
            var existingRoom = await _context.ChatRooms
                .Include(r => r.Participants)
                .Where(r => r.RoomType == RoomType.DepartmentGroupChat && 
                           r.DepartmentId == user.DepartmentId)
                .FirstOrDefaultAsync();

            if (existingRoom != null)
            {
                // Check if user is a participant, add if not
                var isParticipant = existingRoom.Participants.Any(p => p.UserId == userId.Value);
                if (!isParticipant)
                {
                    _context.ChatParticipants.Add(new ChatParticipant
                    {
                        Id = Guid.NewGuid(),
                        ChatRoomId = existingRoom.Id,
                        UserId = userId.Value,
                        Role = ParticipantRole.Participant,
                        JoinedAt = DateTime.UtcNow
                    });
                    await _context.SaveChangesAsync();
                }

                return Ok(new 
                { 
                    ChatRoomId = existingRoom.Id, 
                    RoomName = $"مجموعة {user.Department?.Name ?? "القسم"}",
                    IsLocked = existingRoom.IsLocked,
                    ParticipantCount = existingRoom.Participants.Count
                });
            }

            // Create new department group chat
            var departmentUsers = await _context.Users
                .Where(u => u.DepartmentId == user.DepartmentId)
                .ToListAsync();

            // Explicitly fetch the department manager to ensure they are included
            // (Sometimes manager might not have DepartmentId set in User record)
            var department = await _context.Departments.FindAsync(user.DepartmentId);
            if (department?.ManagerId != null)
            {
                var manager = await _context.Users.FindAsync(department.ManagerId);
                // Add manager if not already in the list
                if (manager != null && !departmentUsers.Any(u => u.Id == manager.Id))
                {
                    departmentUsers.Add(manager);
                }
            }

            var chatRoom = new ChatRoom
            {
                Id = Guid.NewGuid(),
                RoomType = RoomType.DepartmentGroupChat,
                DepartmentId = user.DepartmentId,
                IsLocked = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.ChatRooms.Add(chatRoom);

            // Add all department members (and manager) as participants
            foreach (var member in departmentUsers)
            {
                _context.ChatParticipants.Add(new ChatParticipant
                {
                    Id = Guid.NewGuid(),
                    ChatRoomId = chatRoom.Id,
                    UserId = member.Id,
                    Role = member.Id == department?.ManagerId  // Check if user is the actual manager
                        ? ParticipantRole.Admin 
                        : ParticipantRole.Participant,
                    JoinedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();

            return Ok(new 
            { 
                ChatRoomId = chatRoom.Id, 
                RoomName = $"مجموعة {user.Department?.Name ?? "القسم"}",
                IsLocked = false,
                ParticipantCount = departmentUsers.Count
            });
        }

        #endregion

        #region Contact Discovery & Room Creation

        /// <summary>
        /// Get available contacts for the current user
        /// </summary>
        [HttpGet("AvailableContacts")]
        public async Task<IActionResult> GetAvailableContacts()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return NotFound("User not found.");

            var contacts = new List<AvailableContactDto>();

            if (user.Role == Role.Employee)
            {
                // Employees can only chat individually with HR
                // Same-department communication is via group chat only
                var hrUsers = await _context.Users
                    .Where(u => u.Role == Role.HR && u.CompanyId == user.CompanyId)
                    .ToListAsync();

                foreach (var hr in hrUsers)
                {
                    var existingRoom = await GetExistingRoomBetweenUsers(userId.Value, hr.Id);
                    contacts.Add(new AvailableContactDto
                    {
                        UserId = hr.Id,
                        Name = hr.Name,
                        DepartmentName = "HR",
                        Role = "HR",
                        ExistingChatRoomId = existingRoom
                    });
                }
            }
            else if (user.Role == Role.HR)
            {
                // HR can chat with all employees
                var allEmployees = await _context.Users
                    .Where(u => u.Id != userId.Value && u.CompanyId == user.CompanyId)
                    .Include(u => u.Department)
                    .ToListAsync();

                foreach (var emp in allEmployees)
                {
                    var existingRoom = await GetExistingRoomBetweenUsers(userId.Value, emp.Id);
                    contacts.Add(new AvailableContactDto
                    {
                        UserId = emp.Id,
                        Name = emp.Name,
                        DepartmentName = emp.Department?.Name,
                        Role = emp.Role.ToString(),
                        ExistingChatRoomId = existingRoom
                    });
                }
            }
            else if (user.Role == Role.DepartmentManager)
            {
                // Department heads communicate with their department via group chat only
                // Can only have individual chats with HR
                var hrUsers = await _context.Users
                    .Where(u => u.Role == Role.HR && u.CompanyId == user.CompanyId)
                    .ToListAsync();
                foreach (var hr in hrUsers)
                {
                    var existingRoom = await GetExistingRoomBetweenUsers(userId.Value, hr.Id);
                    contacts.Add(new AvailableContactDto
                    {
                        UserId = hr.Id,
                        Name = hr.Name,
                        DepartmentName = "HR",
                        Role = "HR",
                        ExistingChatRoomId = existingRoom
                    });
                }
            }

            return Ok(contacts);
        }

        /// <summary>
        /// Create or get chat room with a colleague or HR
        /// </summary>
        [HttpPost("CreateRoom/{otherUserId}")]
        public async Task<IActionResult> CreateChatRoom(int otherUserId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return NotFound("User not found.");

            var otherUser = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == otherUserId);

            if (otherUser == null) return NotFound("Other user not found.");

            // Prevent Admin-HR chats
            if ((user.Role == Role.admin && otherUser.Role == Role.HR) ||
                (user.Role == Role.HR && otherUser.Role == Role.admin))
            {
                return BadRequest("لا يمكن إنشاء محادثات بين الأدمن وموظفي HR.");
            }

            // Check if room already exists
            var existingRoom = await GetExistingRoomBetweenUsers(userId.Value, otherUserId);
            if (existingRoom != null)
            {
                return Ok(new { ChatRoomId = existingRoom, Message = "Chat room already exists." });
            }

            // Validate permissions
            bool canChat = false;
            RoomType roomType = RoomType.DepartmentChat;

            // Only HR can have individual chats with anyone
            // Same-department communication is via group chat only
            if (user.Role == Role.HR || otherUser.Role == Role.HR)
            {
                // HR can chat with anyone
                canChat = true;
                roomType = RoomType.HRChat;
            }
            // Cross-department chats require request approval (handled separately)
            // Same-department individual chats are no longer allowed

            if (!canChat)
                return Forbid("Individual chats are only available with HR. For department communication, use the department group chat.");

            // Create room
            var chatRoom = new ChatRoom
            {
                Id = Guid.NewGuid(),
                RoomType = roomType,
                IsLocked = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.ChatRooms.Add(chatRoom);

            // Add participants
            _context.ChatParticipants.Add(new ChatParticipant
            {
                Id = Guid.NewGuid(),
                ChatRoomId = chatRoom.Id,
                UserId = userId.Value,
                Role = ParticipantRole.Participant,
                JoinedAt = DateTime.UtcNow
            });

            _context.ChatParticipants.Add(new ChatParticipant
            {
                Id = Guid.NewGuid(),
                ChatRoomId = chatRoom.Id,
                UserId = otherUserId,
                Role = ParticipantRole.Participant,
                JoinedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return Ok(new { ChatRoomId = chatRoom.Id, Message = "Chat room created successfully." });
        }

        #endregion

        #region Chat Requests (Department Head Approval)

        /// <summary>
        /// Get all department heads (for employees to request chat)
        /// </summary>
        [HttpGet("DepartmentHeads")]
        public async Task<IActionResult> GetDepartmentHeads()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            // Get current user to check their manager
            var currentUser = await _context.Users.FindAsync(userId.Value);
            if (currentUser == null) return NotFound("User not found.");

            var deptHeads = await _context.Users
                .Where(u => u.Role == Role.DepartmentManager && 
                           (currentUser.ManagerId == null || u.Id != currentUser.ManagerId)) // Exclude own manager
                .Include(u => u.Department)
                .Select(u => new AvailableContactDto
                {
                    UserId = u.Id,
                    Name = u.Name,
                    DepartmentName = u.Department != null ? u.Department.Name : "No Department",
                    Role = "Department Head",
                    ExistingChatRoomId = null
                })
                .ToListAsync();

            return Ok(deptHeads);
        }

        /// <summary>
        /// Create a chat request to talk with a department head
        /// </summary>
        [HttpPost("RequestChatWithHead")]
        public async Task<IActionResult> RequestChatWithDepartmentHead([FromBody] CreateChatRequestDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var requester = await _context.Users
                .Include(u => u.Manager)
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (requester == null) return NotFound("User not found.");

            if (requester.Role != Role.Employee)
                return Forbid("Only employees can submit chat requests.");

            var targetHead = await _context.Users.FindAsync(dto.TargetDepartmentHeadId);
            if (targetHead == null || targetHead.Role != Role.DepartmentManager)
                return BadRequest("Target user is not a department head.");

            if (requester.ManagerId == null)
                return BadRequest("You do not have a direct manager (Department Head) assigned.");

            var requesterDeptHead = await _context.Users.FindAsync(requester.ManagerId.Value);
            if (requesterDeptHead == null || requesterDeptHead.Role != Role.DepartmentManager)
                return BadRequest("Your manager is not a department head.");

            // Prevent requesting chat with own department head (use group chat instead)
            if (dto.TargetDepartmentHeadId == requester.ManagerId.Value)
                return BadRequest("Cannot request individual chat with your own department head. Please use the Department Group Chat.");

            // Check if request already exists
            var existingRequest = await _context.ChatRequests
                .Where(cr => cr.RequesterId == userId.Value &&
                            cr.TargetDepartmentHeadId == dto.TargetDepartmentHeadId &&
                            cr.Status == ChatRequestStatus.Pending)
                .FirstOrDefaultAsync();

            if (existingRequest != null)
                return BadRequest("You already have a pending request with this department head.");

            // Create request
            var chatRequest = new ChatRequest
            {
                Id = Guid.NewGuid(),
                RequesterId = userId.Value,
                TargetDepartmentHeadId = dto.TargetDepartmentHeadId,
                RequesterDepartmentHeadId = requester.ManagerId.Value,
                RequesterDeptHeadApproval = ApprovalStatus.Pending,
                TargetDeptHeadApproval = ApprovalStatus.Pending,
                Status = ChatRequestStatus.Pending,
                CreatedAt = DateTime.UtcNow
            };

            _context.ChatRequests.Add(chatRequest);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Chat request submitted successfully. Awaiting approvals from both department heads.", RequestId = chatRequest.Id });
        }

        /// <summary>
        /// Get pending chat requests that need approval (for department heads)
        /// </summary>
        [HttpGet("PendingApprovals")]
        public async Task<IActionResult> GetPendingApprovals()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.DepartmentManager)
                return Forbid("Only department heads can view pending approvals.");

            // Get requests where this user needs to approve
            var requests = await _context.ChatRequests
                .Where(cr => cr.Status == ChatRequestStatus.Pending &&
                            (cr.RequesterDepartmentHeadId == userId.Value ||
                             cr.TargetDepartmentHeadId == userId.Value))
                .Include(cr => cr.Requester)
                .Include(cr => cr.TargetDepartmentHead)
                .Include(cr => cr.RequesterDepartmentHead)
                .OrderByDescending(cr => cr.CreatedAt)
                .ToListAsync();

            var requestDtos = requests.Select(cr => new ChatRequestDto
            {
                Id = cr.Id,
                RequesterId = cr.RequesterId,
                RequesterName = cr.Requester.Name,
                TargetDepartmentHeadId = cr.TargetDepartmentHeadId,
                TargetDepartmentHeadName = cr.TargetDepartmentHead.Name,
                RequesterDepartmentHeadId = cr.RequesterDepartmentHeadId,
                RequesterDepartmentHeadName = cr.RequesterDepartmentHead.Name,
                RequesterDeptHeadApproval = cr.RequesterDeptHeadApproval.ToString(),
                TargetDeptHeadApproval = cr.TargetDeptHeadApproval.ToString(),
                Status = cr.Status.ToString(),
                CreatedAt = cr.CreatedAt,
                ChatRoomId = cr.ChatRoomId
            }).ToList();

            return Ok(requestDtos);
        }

        /// <summary>
        /// Approve a chat request
        /// </summary>
        [HttpPost("ApproveRequest/{requestId}")]
        public async Task<IActionResult> ApproveRequest(Guid requestId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.DepartmentManager)
                return Forbid("Only department heads can approve requests.");

            var request = await _context.ChatRequests
                .Include(cr => cr.Requester)
                .Include(cr => cr.TargetDepartmentHead)
                .Include(cr => cr.RequesterDepartmentHead)
                .FirstOrDefaultAsync(cr => cr.Id == requestId);

            if (request == null) return NotFound("Request not found.");

            if (request.Status != ChatRequestStatus.Pending)
                return BadRequest("This request has already been processed.");

            // Determine which approval to update
            if (request.RequesterDepartmentHeadId == userId.Value)
            {
                request.RequesterDeptHeadApproval = ApprovalStatus.Approved;
            }
            else if (request.TargetDepartmentHeadId == userId.Value)
            {
                request.TargetDeptHeadApproval = ApprovalStatus.Approved;
            }
            else
            {
                return Forbid("You are not authorized to approve this request.");
            }

            // Check if both approvals are granted
            if (request.RequesterDeptHeadApproval == ApprovalStatus.Approved &&
                request.TargetDeptHeadApproval == ApprovalStatus.Approved)
            {
                // Create chat room
                var chatRoom = new ChatRoom
                {
                    Id = Guid.NewGuid(),
                    RoomType = RoomType.CrossDepartmentChat,
                    IsLocked = false,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.ChatRooms.Add(chatRoom);

                // Add participants (requester and target department head)
                _context.ChatParticipants.Add(new ChatParticipant
                {
                    Id = Guid.NewGuid(),
                    ChatRoomId = chatRoom.Id,
                    UserId = request.RequesterId,
                    Role = ParticipantRole.Participant,
                    JoinedAt = DateTime.UtcNow
                });

                _context.ChatParticipants.Add(new ChatParticipant
                {
                    Id = Guid.NewGuid(),
                    ChatRoomId = chatRoom.Id,
                    UserId = request.TargetDepartmentHeadId,
                    Role = ParticipantRole.Participant,
                    JoinedAt = DateTime.UtcNow
                });

                request.ChatRoomId = chatRoom.Id;
                request.Status = ChatRequestStatus.Approved;
                request.ResolvedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                return Ok(new { Message = "Request approved! Chat room created.", ChatRoomId = chatRoom.Id });
            }
            else
            {
                await _context.SaveChangesAsync();
                return Ok(new { Message = "Your approval has been recorded. Awaiting approval from the other department head." });
            }
        }

        /// <summary>
        /// Reject a chat request
        /// </summary>
        [HttpPost("RejectRequest/{requestId}")]
        public async Task<IActionResult> RejectRequest(Guid requestId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.DepartmentManager)
                return Forbid("Only department heads can reject requests.");

            var request = await _context.ChatRequests.FindAsync(requestId);
            if (request == null) return NotFound("Request not found.");

            if (request.Status != ChatRequestStatus.Pending)
                return BadRequest("This request has already been processed.");

            // Determine which approval to update
            if (request.RequesterDepartmentHeadId == userId.Value)
            {
                request.RequesterDeptHeadApproval = ApprovalStatus.Rejected;
            }
            else if (request.TargetDepartmentHeadId == userId.Value)
            {
                request.TargetDeptHeadApproval = ApprovalStatus.Rejected;
            }
            else
            {
                return Forbid("You are not authorized to reject this request.");
            }

            request.Status = ChatRequestStatus.Rejected;
            request.ResolvedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Request rejected." });
        }

        /// <summary>
        /// Get my chat requests (for employees to track their requests)
        /// </summary>
        [HttpGet("MyRequests")]
        public async Task<IActionResult> GetMyRequests()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var requests = await _context.ChatRequests
                .Where(cr => cr.RequesterId == userId.Value)
                .Include(cr => cr.TargetDepartmentHead)
                .Include(cr => cr.RequesterDepartmentHead)
                .OrderByDescending(cr => cr.CreatedAt)
                .ToListAsync();

            var requestDtos = requests.Select(cr => new ChatRequestDto
            {
                Id = cr.Id,
                RequesterId = cr.RequesterId,
                RequesterName = "You",
                TargetDepartmentHeadId = cr.TargetDepartmentHeadId,
                TargetDepartmentHeadName = cr.TargetDepartmentHead.Name,
                RequesterDepartmentHeadId = cr.RequesterDepartmentHeadId,
                RequesterDepartmentHeadName = cr.RequesterDepartmentHead.Name,
                RequesterDeptHeadApproval = cr.RequesterDeptHeadApproval.ToString(),
                TargetDeptHeadApproval = cr.TargetDeptHeadApproval.ToString(),
                Status = cr.Status.ToString(),
                CreatedAt = cr.CreatedAt,
                ChatRoomId = cr.ChatRoomId
            }).ToList();

            return Ok(requestDtos);
        }

        #endregion

        #region Admin Monitoring

        /// <summary>
        /// Get all chat rooms (Admin only, read-only)
        /// </summary>
        [HttpGet("AllRoomsAdmin")]
        public async Task<IActionResult> GetAllRoomsAdmin()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            if (user.Role != Role.admin)
                return Forbid("Only admins can view all chat rooms.");

            var rooms = await _context.ChatRooms
                .Include(r => r.Participants)
                    .ThenInclude(p => p.User)
                .Include(r => r.Department)
                .Include(r => r.Messages.OrderByDescending(m => m.SentAt).Take(1))
                .ToListAsync();

            var roomDtos = new List<ChatRoomDto>();

            foreach (var room in rooms)
            {
                var participants = room.Participants.Select(p => p.User.Name).ToList();
                var participantNames = string.Join(" & ", participants);

                var lastMessage = room.Messages.FirstOrDefault();

                // For department group chats, show department name with "قسم" prefix
                string displayName = participantNames;
                string? departmentName = null;

                if (room.RoomType == RoomType.DepartmentGroupChat && room.Department != null)
                {
                    displayName = $"قسم {room.Department.Name}";
                    departmentName = room.Department.Name;
                }
                else if (room.Name == "HR Group")
                {
                    displayName = "قسم HR";
                    departmentName = "HR";
                }

                roomDtos.Add(new ChatRoomDto
                {
                    Id = room.Id,
                    RoomType = room.RoomType.ToString(),
                    IsLocked = room.IsLocked,
                    OtherParticipantName = displayName,
                    OtherParticipantId = null,
                    DepartmentName = departmentName,
                    CreatedAt = room.CreatedAt,
                    LastMessageAt = lastMessage?.SentAt,
                    LastMessageText = lastMessage?.MessageText,
                    UnreadCount = 0
                });
            }

            return Ok(roomDtos.OrderByDescending(r => r.LastMessageAt ?? r.CreatedAt));
        }

        #endregion


        /// <summary>
        /// Admin-only endpoint to create missing chat rooms for existing employees
        /// </summary>
        [HttpPost("InitializeMissingChatRooms")]
        [Authorize(Roles = "admin")]
        public async Task<IActionResult> InitializeMissingChatRooms()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var admin = await _context.Users.FindAsync(userId);
            if (admin == null) return NotFound("Admin not found.");

            int? companyId = admin.CompanyId;
            
            int createdGroupChats = 0;
            int createdHRChats = 0;

            // 1. Create/Update Department Group Chats (ONLY for admin's company)
            var departments = await _context.Departments
                .Include(d => d.Manager)
                .Where(d => d.Manager.CompanyId == companyId)
                .ToListAsync();

            foreach (var dept in departments)
            {
                // Find or create department group chat
                var groupChat = await _context.ChatRooms
                    .FirstOrDefaultAsync(r => r.DepartmentId == dept.Id && 
                                              r.RoomType == RoomType.DepartmentGroupChat);

                if (groupChat == null)
                {
                    // Create new department group chat
                    groupChat = new ChatRoom
                    {
                        Name = $"مجموعة {dept.Name}",
                        RoomType = RoomType.DepartmentGroupChat,
                        DepartmentId = dept.Id,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.ChatRooms.Add(groupChat);
                    await _context.SaveChangesAsync();
                    createdGroupChats++;
                }

                // Get all employees in this department
                var deptEmployees = await _context.Users
                    .Where(u => u.DepartmentId == dept.Id)
                    .ToListAsync();

                // Add missing participants
                var existingParticipants = await _context.ChatParticipants
                    .Where(p => p.ChatRoomId == groupChat.Id)
                    .Select(p => p.UserId)
                    .ToListAsync();

                foreach (var employee in deptEmployees)
                {
                    if (!existingParticipants.Contains(employee.Id))
                    {
                        _context.ChatParticipants.Add(new ChatParticipant
                        {
                            ChatRoomId = groupChat.Id,
                            UserId = employee.Id
                        });
                    }
                }
            }

            await _context.SaveChangesAsync();

            // 2. Create HR-Employee Individual Chats (ONLY for admin's company)
            var employees = await _context.Users
                .Where(u => (u.Role == Role.Employee || u.Role == Role.DepartmentManager) && 
                            u.CompanyId == companyId)
                .ToListAsync();

            var hrUsers = await _context.Users
                .Where(u => u.Role == Role.HR && u.CompanyId == companyId)
                .ToListAsync();

            foreach (var employee in employees)
            {
                foreach (var hr in hrUsers.Where(h => h.CompanyId == employee.CompanyId))
                {
                    // Check if chat already exists
                    var existingChat = await _context.ChatRooms
                        .Include(r => r.Participants)
                        .Where(r => r.RoomType == RoomType.HRChat)
                        .Where(r => r.Participants.Any(p => p.UserId == hr.Id) &&
                                    r.Participants.Any(p => p.UserId == employee.Id))
                        .FirstOrDefaultAsync();

                    if (existingChat == null)
                    {
                        // Create new HR-Employee chat
                        var hrChat = new ChatRoom
                        {
                            Name = $"{hr.Name} - {employee.Name}",
                            RoomType = RoomType.HRChat,
                            CreatedAt = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        };
                        _context.ChatRooms.Add(hrChat);
                        await _context.SaveChangesAsync();

                        // Add participants
                        _context.ChatParticipants.AddRange(
                            new ChatParticipant { ChatRoomId = hrChat.Id, UserId = hr.Id },
                            new ChatParticipant { ChatRoomId = hrChat.Id, UserId = employee.Id }
                        );
                        
                        createdHRChats++;
                    }
                }
            }

            await _context.SaveChangesAsync();

            return Ok(new 
            { 
                message = $"تم إنشاء {createdGroupChats} مجموعة قسم و {createdHRChats} محادثة HR",
                createdGroupChats,
                createdHRChats,
                totalCreated = createdGroupChats + createdHRChats
            });
        }

        #region Helper Methods

        private async Task<Guid?> GetExistingRoomBetweenUsers(int user1Id, int user2Id)
        {
            var user1Rooms = await _context.ChatParticipants
                .Where(cp => cp.UserId == user1Id)
                .Select(cp => cp.ChatRoomId)
                .ToListAsync();

            var user2Rooms = await _context.ChatParticipants
                .Where(cp => cp.UserId == user2Id)
                .Select(cp => cp.ChatRoomId)
                .ToListAsync();

            var commonRoom = user1Rooms.Intersect(user2Rooms).FirstOrDefault();

            return commonRoom == Guid.Empty ? null : commonRoom;
        }

        #endregion
    }
}
