using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.Models;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ZoneController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public ZoneController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet("GetLatest")]
        public async Task<IActionResult> GetLatest()
        {
            var zone = await _context.Zones
                .OrderByDescending(z => z.CreatedAt)
                .FirstOrDefaultAsync();

            if (zone == null)
            {
                return NotFound("No zone defined.");
            }

            return Ok(zone);
        }

        [HttpPost("SetZone")]
        [Authorize(Roles = "admin")]
        public async Task<IActionResult> SetZone([FromBody] ZoneDto dto)
        {
            // Optional: Deactivate old zones or just create new one
            var zone = new Zone
            {
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                Radius = dto.Radius,
                CreatedAt = DateTime.UtcNow
            };

            _context.Zones.Add(zone);
            await _context.SaveChangesAsync();

            return Ok(zone);
        }
    }

    public class ZoneDto
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double Radius { get; set; }
    }
}
