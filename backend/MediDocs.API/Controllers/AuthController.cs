using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly IConfiguration _config;
        private readonly DBHandler _db;

        public AuthController(ILoggerManager logger, IConfiguration config, DBHandler db)
        {
            _logger = logger;
            _config = config;
            _db = db;
        }

        // Simple demo login — accepts any non-empty credentials and issues a
        // signed JWT. Swap for real user validation against MySQL as needed.
        [HttpPost("login")]
        [AllowAnonymous]
        public ActionResult Login([FromBody] JObject body)
        {
            try
            {
                string username = body["username"]?.ToString() ?? "";
                string password = body["password"]?.ToString() ?? "";

                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    return BadRequest(new { success = false, message = "username and password are required", action = "", data = new JObject() });
                }

                var claims = new JObject
                {
                    { "userid", "1" },
                    { "email", username },
                    { "name", username },
                    { "role_type", "CLERK" }
                };

                var jwt = new JwtUtilsHandler(_logger, _config);
                string token = jwt.GenerateJwtToken(claims);

                _db.AddAuditTrail(username, "LOGIN", "User logged in", Request.Path.ToString(),
                    Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "");

                return Ok(new
                {
                    success = true,
                    message = "Login successful",
                    action = "",
                    data = new JObject
                    {
                        { "accessToken", token },
                        { "username", username }
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("Login: " + ex.Message);
                return StatusCode(500, new { success = false, message = "Server error", action = "", data = new JObject() });
            }
        }
    }
}
