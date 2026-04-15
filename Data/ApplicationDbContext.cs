using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Models;

namespace YousefZuaianatAPI.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Request> Requests { get; set; }
        public DbSet<UserTask> UserTasks { get; set; }
        public DbSet<LeaveBalance> LeaveBalances { get; set; }
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<Zone> Zones { get; set; }
        public DbSet<SalarySlip> SalarySlips { get; set; }
        public DbSet<SalaryHistory> SalaryHistories { get; set; }
        
        // Chat System
        public DbSet<ChatRoom> ChatRooms { get; set; }
        public DbSet<ChatParticipant> ChatParticipants { get; set; }
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<ChatRequest> ChatRequests { get; set; }
        
        // Notifications
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<UserDevice> UserDevices { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // User - Department (Employee Relationship)
            modelBuilder.Entity<User>()
                .HasOne(u => u.Department)
                .WithMany(d => d.Employees)
                .HasForeignKey(u => u.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict); // Prevent cascade delete

            // Department - User (Manager Relationship)
            modelBuilder.Entity<Department>()
                .HasOne(d => d.Manager)
                .WithMany() // Manager can be manager of one department? Or just one-to-one?
                            // User model doesn't have "ManagedDepartment" navigation yet, but we can map it one-way if needed.
                            // If we want One-to-One: .WithOne(u => u.ManagedDepartment) <-- User needs this prop
                            // For now, let's keep it simple. Department has one Manager. 
                .HasForeignKey(d => d.ManagerId)
                .OnDelete(DeleteBehavior.Restrict);

            // User - Manager (Self-referencing)
            modelBuilder.Entity<User>()
                .HasOne(u => u.Manager)
                .WithMany() // Explicitly one-to-many
                .HasForeignKey(u => u.ManagerId)
                .OnDelete(DeleteBehavior.Restrict);

            // Request - User
            modelBuilder.Entity<Request>()
                .HasOne(r => r.User)
                .WithMany(u => u.Requests)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // ChatRoom - LockedBy User
            modelBuilder.Entity<ChatRoom>()
                .HasOne(cr => cr.LockedBy)
                .WithMany()
                .HasForeignKey(cr => cr.LockedById)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatParticipant - ChatRoom
            modelBuilder.Entity<ChatParticipant>()
                .HasOne(cp => cp.ChatRoom)
                .WithMany(cr => cr.Participants)
                .HasForeignKey(cp => cp.ChatRoomId)
                .OnDelete(DeleteBehavior.Cascade);

            // ChatParticipant - User
            modelBuilder.Entity<ChatParticipant>()
                .HasOne(cp => cp.User)
                .WithMany()
                .HasForeignKey(cp => cp.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatMessage - ChatRoom
            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.ChatRoom)
                .WithMany(cr => cr.Messages)
                .HasForeignKey(cm => cm.ChatRoomId)
                .OnDelete(DeleteBehavior.Cascade);

            // ChatMessage - Sender
            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.Sender)
                .WithMany()
                .HasForeignKey(cm => cm.SenderId)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatRequest - Requester
            modelBuilder.Entity<ChatRequest>()
                .HasOne(cr => cr.Requester)
                .WithMany()
                .HasForeignKey(cr => cr.RequesterId)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatRequest - TargetDepartmentHead
            modelBuilder.Entity<ChatRequest>()
                .HasOne(cr => cr.TargetDepartmentHead)
                .WithMany()
                .HasForeignKey(cr => cr.TargetDepartmentHeadId)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatRequest - RequesterDepartmentHead
            modelBuilder.Entity<ChatRequest>()
                .HasOne(cr => cr.RequesterDepartmentHead)
                .WithMany()
                .HasForeignKey(cr => cr.RequesterDepartmentHeadId)
                .OnDelete(DeleteBehavior.Restrict);

            // ChatRequest - ChatRoom (optional, created when approved)
            modelBuilder.Entity<ChatRequest>()
                .HasOne(cr => cr.ChatRoom)
                .WithMany()
                .HasForeignKey(cr => cr.ChatRoomId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
