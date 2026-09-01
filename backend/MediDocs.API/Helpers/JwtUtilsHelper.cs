using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json.Linq;
using System.Text;
using MediDocs.API.Models;

namespace MediDocs.API.Helpers
{
    public class JwtUtilsHandler
    {
        private readonly ILoggerManager logger;
        private readonly IConfiguration config;
        private DBHandler db = null!;

        public JwtUtilsHandler(ILoggerManager logger, IConfiguration config)
        {
            this.logger = logger;
            this.config = config;
        }

        public JwtUtilsHandler(ILoggerManager logger, IConfiguration config, DBHandler db) : this(logger, config)
        {
            this.db = db;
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
                expires: DateTime.UtcNow.AddMinutes(config.GetValue<int>("Jwt:AccessTokenExpiryMinutes", 60)),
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

        // ── Refresh tokens (BCrypt-hashed in DB, single-active-session) ────
        public string GenerateRefreshToken()
        {
            return Guid.NewGuid().ToString() + "-" + Guid.NewGuid().ToString();
        }

        public string HashRefreshToken(string plain)
        {
            return BCrypt.Net.BCrypt.HashPassword(plain, 11);
        }

        public bool SaveRefreshToken(long userId, string plainRefreshToken, DateTime expiresAt)
        {
            string hashed = HashRefreshToken(plainRefreshToken);
            long id = db.AddRefreshToken(userId, hashed, expiresAt);
            return id > 0;
        }

        public long ValidateRefreshToken(string plainRefreshToken)
        {
            return db.GetUserIdFromRefreshToken(plainRefreshToken);
        }

        public bool RevokeRefreshToken(string plainRefreshToken, string ipAddress)
        {
            return db.RevokeRefreshToken(plainRefreshToken, ipAddress);
        }

        public bool RevokeAllUserTokens(long userId)
        {
            return db.RevokeAllUserRefreshTokens(userId);
        }
    }
}