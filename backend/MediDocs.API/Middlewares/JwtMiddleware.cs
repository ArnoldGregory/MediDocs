using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace MediDocs.API.Middlewares
{
    public class JwtMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IConfiguration _config;

        public JwtMiddleware(RequestDelegate next, IConfiguration config)
        {
            _next = next;
            _config = config;
        }

        public async Task Invoke(HttpContext context)
        {
            var token = context.Request.Headers["Authorization"].FirstOrDefault()?.Split(" ").Last();
            var path = context.Request.Path.Value ?? "";

            // Public endpoints (Swagger / static assets) - read-only onboarding
            if (!string.IsNullOrEmpty(token))
            {
                AttachUserToContext(context, token);
            }
            else if (path.StartsWith("/api/") && !IsPublicEndpoint(path))
            {
                // non-authorized requests will still flow; controllers gate if needed
            }

            await _next(context);
        }

        private static bool IsPublicEndpoint(string path)
        {
            return path.StartsWith("/api/auth");
        }

        private void AttachUserToContext(HttpContext context, string token)
        {
            try
            {
                var tokenHandler = new JwtSecurityTokenHandler();
                var key = Encoding.UTF8.GetBytes(_config["Jwt:Key"]!);
                tokenHandler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    ValidateIssuer = true,
                    ValidIssuer = _config["Jwt:Issuer"],
                    ValidateAudience = true,
                    ValidAudience = _config["Jwt:Issuer"],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                }, out SecurityToken validatedToken);

                var jwtToken = (JwtSecurityToken)validatedToken;
                context.Items["user_id"] = jwtToken.Claims.FirstOrDefault(c => c.Type == "userid")?.Value ?? "0";
                context.Items["name"] = jwtToken.Claims.FirstOrDefault(c => c.Type == "name")?.Value ?? "";
                context.Items["email"] = jwtToken.Claims.FirstOrDefault(c => c.Type == "email")?.Value ?? "";
                context.Items["role"] = jwtToken.Claims.FirstOrDefault(c => c.Type == "role_type")?.Value ?? "";
            }
            catch (Exception)
            {
                // do nothing if JWT validation fails - controller will treat as unauth
            }
        }
    }

    public static class JwtMiddlewareExtensions
    {
        public static IApplicationBuilder UseJwtMiddleware(this IApplicationBuilder builder)
            => builder.UseMiddleware<JwtMiddleware>();
    }
}
