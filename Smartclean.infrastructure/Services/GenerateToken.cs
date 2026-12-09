using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Smartclean.core.Entities;
using Smartclean.core.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Collections.Generic;

namespace Smartclean.infrastructure.Services
{
    public class GenerateToken : IGenerateToken
    {
        private readonly IConfiguration _configuration;

        public GenerateToken(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string GetAndCreateToken(
            AppUser user,
            IList<string> roles)
        {
            List<Claim> claims = new List<Claim>()
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    user.Id),

                new Claim(
                    ClaimTypes.Name,
                    user.UserName!),

                new Claim(
                    ClaimTypes.Email,
                    user.Email!)
            };

            foreach (var role in roles)
            {
                claims.Add(
                    new Claim(ClaimTypes.Role, role));
            }

            var security = _configuration["Token:Secret"]
                ?? throw new InvalidOperationException(
                    "JWT Secret is missing.");

            var key = Encoding.UTF8.GetBytes(security);

            SigningCredentials credentials =
                new SigningCredentials(
                    new SymmetricSecurityKey(key),
                    SecurityAlgorithms.HmacSha256Signature
                );

            var now = DateTime.UtcNow;

            SecurityTokenDescriptor tokenDescriptor =
                new SecurityTokenDescriptor()
                {
                    Subject = new ClaimsIdentity(claims),
                    Expires = now.AddHours(1),
                    Issuer = _configuration["Token:Issuer"],
                    SigningCredentials = credentials,
                    NotBefore = now,
                    IssuedAt = now
                };

            JwtSecurityTokenHandler handler =
                new JwtSecurityTokenHandler();

            var token = handler.CreateToken(tokenDescriptor);

            return handler.WriteToken(token);
        }
    }
}