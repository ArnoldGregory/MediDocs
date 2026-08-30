using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json.Linq;
using System.Text;

namespace MediDocs.API.Helpers
{
    public class JwtUtilsHandler
    {
        private readonly ILoggerManager logger;
        private readonly IConfiguration config;

        public JwtUtilsHandler(ILoggerManager logger, IConfiguration config)
        {
            this.logger = logger;
            this.config = config;
        }

        public string GenerateJwtToken(JObject claims)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claimList = new List<Claim>();
            foreach (var prop in claims.Properties())
            {
                claimList.Add(new Claim(prop.Name, claims[prop.Name]?.ToString() ?? ""));
            }

            var token = new JwtSecurityToken(
                issuer: config["Jwt:Issuer"],
                audience: config["Jwt:Issuer"],
                claims: claimList,
                expires: DateTime.UtcNow.AddMinutes(config.GetValue<int>("Jwt:AccessTokenExpiryMinutes", 1440)),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public bool ValidateJwtToken(string token)
        {
            try
            {
                var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
                var handler = new JwtSecurityTokenHandler();
                var validation = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = key,
                    ValidateIssuer = true,
                    ValidIssuer = config["Jwt:Issuer"],
                    ValidateAudience = true,
                    ValidAudience = config["Jwt:Issuer"],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
                handler.ValidateToken(token, validation, out _);
                return true;
            }
            catch (Exception ex)
            {
                logger.LogError("ValidateJwtToken: " + ex.Message);
                return false;
            }
        }
    }
}
