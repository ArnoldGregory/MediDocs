using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/menus")]
    public class MenuController : ControllerBase
    {
        private readonly DBHandler dbhandler;
        private readonly ILoggerManager logger;

        public MenuController(DBHandler mydbhandler, ILoggerManager loggerManager)
        {
            dbhandler = mydbhandler;
            logger = loggerManager;
        }

        // GET /api/menus?pageaccessed=/upload
        // role_id (profile_id) comes from the JWT via JwtMiddleware -> HttpContext.Items
        [HttpGet]
        public IActionResult GetMenu([FromQuery] string pageaccessed = "")
        {
            try
            {
                if (!int.TryParse(HttpContext.Items["profile_id"]?.ToString(), out int profileId) || profileId == 0)
                    return Unauthorized(new { success = false, message = "Invalid or missing profile_id in token" });

                if (!int.TryParse(HttpContext.Items["user_id"]?.ToString(), out int userId) || userId == 0)
                    return Unauthorized(new { success = false, message = "Invalid or missing user_id in token" });

                var roleType = HttpContext.Items["role_type"]?.ToString() ?? "CLERK";

                MenuHandler handler = new(dbhandler);
                IList<MenuModel> menuList = handler.GetMenu(profileId, pageaccessed);

                return Ok(new
                {
                    success = true,
                    user_id = userId,
                    profile_id = profileId,
                    facility_id = HttpContext.Items["facility_id"]?.ToString(),
                    email = HttpContext.Items["email"]?.ToString(),
                    role_type = roleType,
                    menu = menuList
                });
            }
            catch (Exception ex)
            {
                logger.LogError("GetMenu: " + ex.Message + " - " + ex.StackTrace);
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { success = false, message = "Server error", action = "", data = new Newtonsoft.Json.Linq.JObject() });
            }
        }
    }
}