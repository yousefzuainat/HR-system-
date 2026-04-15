using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController] // Apply ApiController attribute generally
    [Route("api/[controller]")] // Default route pattern
    public abstract class BaseApiController : ControllerBase
    {
        // Protected helper to easily access current User ID
        protected int? CurrentUserId
        {
            get
            {
                var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst("id")?.Value;

                if (int.TryParse(idClaim, out int id))
                {
                    return id;
                }

                // Fallback for development if needed, but better to return null if not authorized
                // Returning 1 as a fallback ONLY if strictly necessary for testing without Auth token
                // return 1; 
                return null;
            }
        }

        // Helper to check role
        protected bool IsInRole(string role)
        {
            return User.IsInRole(role);
        }
    }
}
