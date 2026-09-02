using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using System.Data;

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

        private static UserRow? GetUser(DataTable dt) =>
            dt.Rows.Count > 0 ? UserRow.FromRow(dt.Rows[0]) : null;

        private const string OTP_PURPOSE = "LOGIN";
        private const string OTP_REF_PREFIX = "md-otp-";

        private string OtpRef(long userId) => OTP_REF_PREFIX + userId;

        private int MaxLoginAttempts() => _config.GetValue<int>("Security:MaxLoginAttempts", 5);
        private string OTPDeliveryMode => _config["Security:OTPDelivery"] ?? "Inline";

        // =====================================================================
        // LOGIN — step 1. BCrypt password check, then issues OTP.
        // =====================================================================
        [HttpPost("login")]
        [AllowAnonymous]
        public ActionResult Login([FromBody] JObject body)
        {
            try
            {
                string username = body["username"]?.ToString()?.Trim() ?? "";
                string password = body["password"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    return Bad("username and password are required");
                }

                DataTable userDt = _db.ValidateUserLogin(username);
                UserRow? user = GetUser(userDt);
                if (user == null)
                {
                    _db.LogLoginAttempt(username, "USER", false, MaxLoginAttempts());
                    CaptureAudit(username, "Invalid Login", "User not found", 0);
                    return Forbidden("Invalid credentials");
                }

                if (!BCrypt.Net.BCrypt.Verify(password, user.password ?? ""))
                {
                    _db.LogLoginAttempt(user.email ?? username, user.role_type ?? "USER", false, MaxLoginAttempts());
                    CaptureAudit(username, "Invalid Login", "Wrong password", user.facility_id);

                    DataTable recheck = _db.ValidateUserLoginById(user.id);
                    UserRow? now = GetUser(recheck);
                    if (now?.locked == true)
                        return Forbidden("Account is locked after too many failed attempts. Contact administrator.");
                    return Forbidden("Invalid credentials");
                }

                _db.LogLoginAttempt(user.email ?? username, user.role_type ?? "USER", true, MaxLoginAttempts());

                if (user.locked) return Forbidden("Account is locked");
                if (!user.approved) return Forbidden("Account is not approved");

                string name = (user.first_name ?? "") + " " + (user.last_name ?? "");
                string email = user.email ?? "";

                var provisional = new JObject
                {
                    { "user_id", user.id.ToString() },
                    { "email", email },
                    { "role_type", user.role_type },
                    { "facility_id", user.facility_id.ToString() },
                    { "name", name },
                    { "stage", "login" }
                };

                string otp = new Random().Next(1000, 10000).ToString();
                _db.SaveOtp(user.id, user.role_type ?? "CLERK", email, "", otp, OTP_PURPOSE, OtpRef(user.id));

                // Email OTP delivery: enabled only when Security:OTPDelivery = "Email"
                // AND Security:Smtp:Host is set.  Otherwise we return the OTP inline
                // (demo mode) so that the system is usable without SMTP credentials.
                bool emailSent = false;
                if (OTPDeliveryMode.Equals("Email", StringComparison.OrdinalIgnoreCase))
                    emailSent = SendOtpEmail(email, otp);

                CaptureAudit(email, "Login", emailSent ? "Password OK - OTP sent by email" : "Password OK - OTP issued", user.facility_id);

                return Ok(new
                {
                    success = true,
                    message = emailSent
                        ? "Password verified — check your email for the OTP code"
                        : "Password verified - enter OTP to complete login",
                    action = "VerifyOTP",
                    data = new JObject
                    {
                        { "username", username },
                        { "user_id", user.id.ToString() },
                        { "otp", emailSent ? (string?)null : otp }
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("Login: " + ex.Message + " - " + ex.StackTrace);
                return ServerError();
            }
        }

        // =====================================================================
        // OTP VERIFY — step 2. Issues real access + refresh tokens.
        // =====================================================================
        [HttpPost("otpverify")]
        [AllowAnonymous]
        public ActionResult OTPVerify([FromBody] JObject body)
        {
            try
            {
                string otp = body["otp"]?.ToString() ?? "";
                long userId = Convert.ToInt64(body["user_id"]?.ToString() ?? "0");
                if (string.IsNullOrEmpty(otp) || userId == 0)
                    return Bad("otp and user_id are required");

                DataTable userDt = _db.ValidateUserLoginById(userId);
                UserRow? user = GetUser(userDt);
                if (user == null) return Forbidden("User not found");

                DataTable otpDt = _db.VerifyOtp(user.email ?? "", otp, OtpRef(userId), OTP_PURPOSE);
                if (otpDt.Rows.Count == 0 || Convert.ToInt16(otpDt.Rows[0]["valid"]) != 1)
                    return Forbidden("Invalid or expired OTP");
                if (Convert.ToInt64(otpDt.Rows[0]["user_id"]) != userId)
                    return Forbidden("Invalid or expired OTP");

                string name = (user.first_name ?? "") + " " + (user.last_name ?? "");
                string email = user.email ?? "";

                var claims = new JObject
                {
                    { "user_id", user.id.ToString() },
                    { "profile_id", user.role_id.ToString() },
                    { "email", email },
                    { "role_type", user.role_type },
                    { "facility_id", user.facility_id.ToString() },
                    { "name", name }
                };

                var jwt = new JwtUtilsHandler(_logger, _config, _db);
                string accessToken = jwt.GenerateJwtToken(claims);
                string refreshToken = jwt.GenerateRefreshToken();
                DateTime expiresAt = DateTime.UtcNow.AddDays(_config.GetValue<int>("Jwt:RefreshTokenExpiryDays", 14));

                jwt.RevokeAllUserTokens(user.id);
                jwt.SaveRefreshToken(user.id, refreshToken, expiresAt);

                CaptureAudit(email, "Login", "OTP verified - login complete", user.facility_id);

                return Ok(new
                {
                    success = true,
                    message = "Login complete",
                    action = user.must_change_password ? "ChangePassword" : "Dashboard",
                    data = new JObject
                    {
                        { "accessToken", accessToken },
                        { "refreshToken", refreshToken },
                        { "user_id", user.id.ToString() },
                        { "profile_id", user.role_id.ToString() },
                        { "email", email },
                        { "name", name },
                        { "role_type", user.role_type },
                        { "facility_id", user.facility_id.ToString() },
                        { "change_password", user.must_change_password }
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("OTPVerify: " + ex.Message + " - " + ex.StackTrace);
                return ServerError();
            }
        }

        // =====================================================================
        // REFRESH TOKEN
        // =====================================================================
        [HttpPost("refreshtoken")]
        [AllowAnonymous]
        public ActionResult RefreshToken([FromBody] JObject body)
        {
            try
            {
                string refreshToken = body["refreshToken"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(refreshToken))
                    return Bad("refreshToken is required");

                var jwt = new JwtUtilsHandler(_logger, _config, _db);
                long userId = jwt.ValidateRefreshToken(refreshToken);
                if (userId == 0) return Unauthorized("Invalid or expired refresh token");

                string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                jwt.RevokeRefreshToken(refreshToken, ip);

                DataTable userDt = _db.ValidateUserLoginById(userId);
                UserRow? user = GetUser(userDt);
                if (user == null) return Unauthorized("User not found");

                string name = (user.first_name ?? "") + " " + (user.last_name ?? "");
                var claims = new JObject
                {
                    { "user_id", user.id.ToString() },
                    { "profile_id", user.role_id.ToString() },
                    { "email", user.email ?? "" },
                    { "role_type", user.role_type },
                    { "facility_id", user.facility_id.ToString() },
                    { "name", name }
                };

                string newAccess = jwt.GenerateJwtToken(claims);
                string newRefresh = jwt.GenerateRefreshToken();
                jwt.SaveRefreshToken(user.id, newRefresh, DateTime.UtcNow.AddDays(_config.GetValue<int>("Jwt:RefreshTokenExpiryDays", 14)));

                return Ok(new { success = true, message = "Token refreshed", action = "TokenRefreshed",
                    data = new JObject { { "accessToken", newAccess }, { "refreshToken", newRefresh } } });
            }
            catch (Exception ex)
            {
                _logger.LogError("RefreshToken: " + ex.Message);
                return ServerError();
            }
        }

        // =====================================================================
        // LOGOUT — revoke all refresh tokens
        // =====================================================================
        [HttpPost("logout")]
        public ActionResult Logout([FromBody] JObject body)
        {
            try
            {
                var (userId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                if (userId == 0)
                    userId = Convert.ToInt64(body["user_id"]?.ToString() ?? "0");
                if (userId == 0) return Bad("user_id is required");

                var jwt = new JwtUtilsHandler(_logger, _config, _db);
                jwt.RevokeAllUserTokens(userId);
                CaptureAudit(userId.ToString(), "Logout", "User logged out: " + userId, facilityId);

                return Ok(new { success = true, message = "Logged out from all devices",
                    action = "Logout", data = new JObject() });
            }
            catch (Exception ex)
            {
                _logger.LogError("Logout: " + ex.Message);
                return ServerError();
            }
        }

        // =====================================================================
        // CHANGE PASSWORD
        // =====================================================================
        [HttpPost("changepassword")]
        public ActionResult ChangePassword([FromBody] JObject body)
        {
            try
            {
                var (userId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                if (userId == 0) return Unauthorized("Not authenticated");

                string oldPassword = body["password"]?.ToString() ?? "";
                string newPassword = body["newpassword"]?.ToString() ?? "";
                string confirm = body["confirmpassword"]?.ToString() ?? "";
                if (newPassword != confirm) return Bad("Passwords do not match");
                if (newPassword.Length < 8) return Bad("Password must be at least 8 characters");

                DataTable userDt = _db.ValidateUserLoginById(userId);
                UserRow? user = GetUser(userDt);
                if (user == null) return Forbidden("User not found");
                if (!BCrypt.Net.BCrypt.Verify(oldPassword, user.password ?? ""))
                    return Forbidden("Wrong current password");

                _db.UpdateUserPassword(userId, BCrypt.Net.BCrypt.HashPassword(newPassword, 11));
                _db.SetMustChangePassword(userId, false);
                CaptureAudit(user.email ?? userId.ToString(), "Change Password", "Password changed", facilityId);
                return Ok(new { success = true, message = "Password changed successfully", action = "", data = new JObject() });
            }
            catch (Exception ex)
            {
                _logger.LogError("ChangePassword: " + ex.Message);
                return ServerError();
            }
        }

        // =====================================================================
        // RESET PASSWORD — temp password returned inline (no email gateway).
        // =====================================================================
        [HttpPost("resetpassword")]
        [AllowAnonymous]
        public ActionResult ResetPassword([FromBody] JObject body)
        {
            try
            {
                string username = body["username"]?.ToString()?.Trim() ?? "";
                if (string.IsNullOrEmpty(username))
                    return Bad("username/email is required");

                DataTable userDt = _db.ValidateUserLogin(username);
                UserRow? user = GetUser(userDt);
                if (user == null) return NotFound(new { success = false, message = "No account found", action = "", data = new JObject() });

                string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
                string temp = new string(Enumerable.Repeat(chars, 10).Select(s => s[new Random().Next(s.Length)]).ToArray());

                _db.UpdateUserPassword(user.id, BCrypt.Net.BCrypt.HashPassword(temp, 11));
                _db.SetMustChangePassword(user.id, true);

                CaptureAudit(username, "Reset Password", "Temporary password issued", user.facility_id);
                return Ok(new
                {
                    success = true,
                    message = "Password reset — temporary password issued",
                    action = "",
                    data = new JObject { { "temporary_password", temp } }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("ResetPassword: " + ex.Message);
                return ServerError();
            }
        }

        // ── helpers ─────────────────────────────────────────────────────────
        private void CaptureAudit(string user, string action, string description, long facilityId)
        {
            _db.AddAuditTrail(user, action, description,
                Request.Path.ToString(), HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
        }

        // Sends the OTP by email via SMTP (System.Net.Mail). Returns false when
        // SMTP isn't configured or the send fails, so the caller can fall back to
        // the inline demo flow instead of locking the user out.
        private bool SendOtpEmail(string to, string otp)
        {
            try
            {
                string host = _config["Security:Smtp:Host"] ?? "";
                if (string.IsNullOrWhiteSpace(host)) return false;

                int port = _config.GetValue<int?>("Security:Smtp:Port") ?? 587;
                string sender = _config["Security:Smtp:Sender"] ?? "no-reply@medidocs.local";
                string username = _config["Security:Smtp:Username"] ?? sender;
                string password = _config["Security:Smtp:Password"] ?? "";

                using var smtp = new System.Net.Mail.SmtpClient(host, port)
                {
                    EnableSsl = port == 465 || port == 587,
                    Credentials = new System.Net.NetworkCredential(username, password),
                    Timeout = 15000
                };
                using var msg = new System.Net.Mail.MailMessage(sender, to)
                {
                    Subject = "MediDocs login code",
                    Body = $"Your MediDocs one-time login code is: {otp}\n\nThis code expires in 10 minutes. If you did not request it, please ignore this email.",
                    IsBodyHtml = false
                };
                smtp.Send(msg);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError("SendOtpEmail: " + ex.Message);
                return false;
            }
        }

        private ActionResult Bad(string msg) =>
            StatusCode(StatusCodes.Status400BadRequest, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult NotFound(JObject payload) =>
            StatusCode(StatusCodes.Status404NotFound, payload);

        private ActionResult Forbidden(string msg) =>
            StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult Unauthorized(string msg = "Unauthorized") =>
            StatusCode(StatusCodes.Status401Unauthorized, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}