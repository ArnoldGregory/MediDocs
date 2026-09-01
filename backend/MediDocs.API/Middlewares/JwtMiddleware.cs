using System.IdentityModel.Tokens.Jwt;
using MediDocs.API.Helpers;

namespace MediDocs.API.Middlewares
{
    public class JwtMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IConfiguration _config;
        private readonly ILoggerManager _logger;

        private static readonly string[] PublicRoutes =
        {
            "/api/auth/login",
            "/api/auth/otpverify",
            "/api/auth/refreshtoken",
            "/api/auth/resetpassword",
            "/api/auth/resendotp"
        };

        public JwtMiddleware(RequestDelegate next, IConfiguration config, ILoggerManager logger)
        {
            _next = next;
            _config = config;
            _logger = logger;
        }

        public async Task Invoke(HttpContext context)
        {
            var path = context.Request.Path.Value?.TrimEnd('/').ToLower() ?? "";

            // Swagger, static, and auth public routes pass through.
            bool isSwagger = path.StartsWith("/swagger") || path.StartsWith("/openapi") || path == "/";
            bool isPublic = PublicRoutes.Any(r =>
                path.Equals(r) || (r.EndsWith("/") && path.StartsWith(r)));

            if (isSwagger || isPublic)
            {
                await _next(context);
                return;
            }

            // Every other /api route REQUIRES a valid bearer token.
            var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
            string? token = null;
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                token = authHeader.Substring("Bearer ".Length).Trim();

            if (string.IsNullOrEmpty(token))
            {
                await Unauthorized(context, "Token missing");
                return;
            }

            var jwtUtils = new JwtUtilsHandler(_logger, _config);
            if (!jwtUtils.ValidateJwtToken(token))
            {
                await Unauthorized(context, "Token invalid or expired");
                return;
            }

            ExtractClaimsToContext(context, token);
            await _next(context);
        }

        private void ExtractClaimsToContext(HttpContext context, string token)
        {
            try
            {
                var jwtToken = new JwtSecurityTokenHandler().ReadJwtToken(token);
                context.Items["user_id"] = GetClaim(jwtToken, "user_id");
                context.Items["profile_id"] = GetClaim(jwtToken, "profile_id");
                context.Items["email"] = GetClaim(jwtToken, "email");
                context.Items["role_type"] = GetClaim(jwtToken, "role_type");
                context.Items["facility_id"] = GetClaim(jwtToken, "facility_id");
                context.Items["name"] = GetClaim(jwtToken, "name");
            }
            catch (Exception ex)
            {
                _logger.LogError("ExtractClaimsToContext: " + ex.Message);
            }
        }

        private static string? GetClaim(JwtSecurityToken token, string type)
        {
            return token.Claims.FirstOrDefault(c => c.Type == type)?.Value;
        }

        private static async Task Unauthorized(HttpContext context, string message)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                success = false,
                message = "Unauthorized - " + message,
                action = "",
                data = new Newtonsoft.Json.Linq.JObject()
            });
        }
    }

    public static class JwtMiddlewareExtensions
    {
        public static IApplicationBuilder UseJwtMiddleware(this IApplicationBuilder builder)
            => builder.UseMiddleware<JwtMiddleware>();
    }
}