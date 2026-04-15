using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Services
{
    public class AutoCheckoutBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AutoCheckoutBackgroundService> _logger;

        // Target hour for auto-checkout (5 PM = 17)
        private const int CheckoutHour = 17;

        public AutoCheckoutBackgroundService(IServiceScopeFactory scopeFactory, ILogger<AutoCheckoutBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Auto Checkout Service Started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Use Jordan Time (UTC+3)
                    var now = DateTime.UtcNow.AddHours(3);
                    // Check for 17:00 Jordan Time
                    if (now.Hour >= CheckoutHour)
                    {
                        await ProcessAutoCheckout();
                    }
                    
                    // Wait for 1 minute before checking again
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    // Graceful shutdown
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred in Auto Checkout Service.");
                    // Wait before retrying
                    try 
                    {
                        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                    }
                    catch (OperationCanceledException) { break; }
                }
            }
        }

        private async Task ProcessAutoCheckout()
        {
            using (var scope = _scopeFactory.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                // Use Jordan Time Date
                var today = DateTime.UtcNow.AddHours(3).Date;

                // Find all active attendance records for today not yet checked out
                var activeAttendances = await context.Attendances
                    .Where(a => a.Date == today && a.CheckOutTime == null)
                    .ToListAsync();

                if (activeAttendances.Any())
                {
                    _logger.LogInformation($"Found {activeAttendances.Count} users to auto-checkout.");
                    
                    var autoCheckoutTime = new TimeSpan(CheckoutHour, 0, 0); // 17:00:00

                    foreach (var attendance in activeAttendances)
                    {
                        // Calculate work hours up to 17:00
                        if (attendance.CheckInTime.HasValue)
                        {
                            // Assuming check-in was before 17:00.
                            var duration = autoCheckoutTime - attendance.CheckInTime.Value;
                            if (duration.TotalHours > 0)
                            {
                                attendance.WorkHours = (attendance.WorkHours ?? 0) + (decimal)duration.TotalHours;
                            }
                        }

                        attendance.CheckOutTime = autoCheckoutTime;
                        // attendance.Status = AttendanceStatus.Present; // Status remains Present, just closed.
                    }

                    await context.SaveChangesAsync();
                    _logger.LogInformation("Auto-checkout complete.");
                }
            }
        }
    }
}
