using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/admin")]
    public class AdminController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly DBHandler _db;

        public AdminController(ILoggerManager logger, DBHandler db)
        {
            _logger = logger;
            _db = db;
        }

        public class CreateUserRequest
        {
            public string username { get; set; } = "";
            public string email { get; set; } = "";
            public string first_name { get; set; } = "";
            public string last_name { get; set; } = "";
            public string role_type { get; set; } = "CLERK";
            public long facility_id { get; set; }
            public string? password { get; set; }
        }

        // =====================================================================
        // USER DIRECTORY — admins see every facility, facility staff only theirs.
        // =====================================================================
        [HttpGet("users")]
        public ActionResult Users([FromQuery] string? term)
        {
            try
            {
                var (_, facilityId, role, _, _) = RequestContext.GetCaller(HttpContext);
                if (!RequestContext.IsAdmin(role)) return Forbidden("Only ADMIN can manage users");
                long scope = RequestContext.IsAdmin(role) ? 0 : facilityId;
                var dt = _db.GetUsers(scope, term ?? "");
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Admin users: " + ex.Message); return ServerError(); }
        }

        // =====================================================================
        // CREATE USER — BCrypt hashed, must-change-password on first login.
        // =====================================================================
        [HttpPost("users")]
        public ActionResult CreateUser([FromBody] CreateUserRequest req)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (!RequestContext.IsAdmin(role)) return Forbidden("Only ADMIN can create users");
                if (req == null || string.IsNullOrWhiteSpace(req.username) || string.IsNullOrWhiteSpace(req.email))
                    return Bad("username and email are required");

                long targetFacility = req.facility_id <= 0 ? facilityId : req.facility_id;
                string temp = string.IsNullOrWhiteSpace(req.password)
                    ? RandomPassword(12)
                    : req.password;

                string hash = BCrypt.Net.BCrypt.HashPassword(temp, 11);
                long userId = _db.AddUser(targetFacility, req.username.Trim(), req.email.Trim(), hash,
                    req.first_name ?? "", req.last_name ?? "", req.role_type ?? "CLERK");
                if (userId <= 0) return Bad("Could not create user (check for duplicate username/email)");

                _db.SetMustChangePassword(userId, true);
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "CREATE_USER",
                    $"Created {req.role_type ?? "CLERK"} account {req.username} (facility {targetFacility})",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", targetFacility);

                return Ok(new
                {
                    success = true,
                    message = "User created — temporary password issued on first login",
                    action = "",
                    data = new JObject { { "user_id", userId }, { "temporary_password", temp } }
                });
            }
            catch (Exception ex) { _logger.LogError("CreateUser: " + ex.Message); return ServerError(); }
        }

        // =====================================================================
        // APPROVE / LOCK — lifecycle controls for staff accounts.
        // =====================================================================
        [HttpPost("users/{id:long}/approve")]
        public ActionResult Approve(long id, [FromQuery] bool approved)
        {
            try
            {
                var (_, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (!RequestContext.IsAdmin(role)) return Forbidden("Only ADMIN can approve users");

                _db.ApproveUser(id, approved);
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "APPROVE_USER", $"User {id} {(approved ? "approved" : "un-approved")}",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = approved ? "User approved" : "User un-approved", action = "", data = new JObject { { "user_id", id }, { "approved", approved } } });
            }
            catch (Exception ex) { _logger.LogError("Approve user: " + ex.Message); return ServerError(); }
        }

        [HttpPost("users/{id:long}/lock")]
        public ActionResult Lock(long id, [FromQuery] bool locked)
        {
            try
            {
                var (_, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (!RequestContext.IsAdmin(role)) return Forbidden("Only ADMIN can lock users");

                _db.LockUser(id, locked);
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "LOCK_USER", $"User {id} {(locked ? "locked" : "unlocked")}",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = locked ? "User locked" : "User unlocked", action = "", data = new JObject { { "user_id", id }, { "locked", locked } } });
            }
            catch (Exception ex) { _logger.LogError("Lock user: " + ex.Message); return ServerError(); }
        }

        // =====================================================================
        // RESET PASSWORD — admin-issued temporary password (no email gateway).
        // =====================================================================
        [HttpPost("users/{id:long}/resetpassword")]
        public ActionResult ResetPassword(long id)
        {
            try
            {
                var (_, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (!RequestContext.IsAdmin(role)) return Forbidden("Only ADMIN can reset passwords");

                var userDt = _db.ValidateUserLoginById(id);
                if (userDt.Rows.Count == 0) return Bad("User not found");

                string temp = RandomPassword(12);
                _db.UpdateUserPassword(id, BCrypt.Net.BCrypt.HashPassword(temp, 11));
                _db.SetMustChangePassword(id, true);

                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "RESET_PASSWORD", $"Temporary password issued for user {id}",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = "Temporary password issued", action = "", data = new JObject { { "user_id", id }, { "temporary_password", temp } } });
            }
            catch (Exception ex) { _logger.LogError("Reset password: " + ex.Message); return ServerError(); }
        }

        // ── helpers ─────────────────────────────────────────────────────────
        private static string RandomPassword(int length)
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$";
            return new string(Enumerable.Repeat(chars, length).Select(s => s[Random.Shared.Next(s.Length)]).ToArray());
        }

        private List<Dictionary<string, object>> ToRows(System.Data.DataTable dt)
        {
            var rows = new List<Dictionary<string, object>>();
            foreach (System.Data.DataRow row in dt.Rows)
            {
                var dict = new Dictionary<string, object>();
                foreach (System.Data.DataColumn col in dt.Columns)
                    dict[col.ColumnName] = row[col] == DBNull.Value ? null! : row[col];
                rows.Add(dict);
            }
            return rows;
        }

        private ActionResult Bad(string msg) =>
            StatusCode(StatusCodes.Status400BadRequest, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult Forbidden(string msg) =>
            StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}