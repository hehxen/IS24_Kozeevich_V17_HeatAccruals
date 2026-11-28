using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HeatAccruals.Api;

/// <summary>Создание JWT-токена. Ключ берётся из настроек (user-secrets), в коде его нет.</summary>
public static class TokenService
{
    public const string Issuer = "HeatAccruals";
    public const string Audience = "HeatAccruals.Mobile";

    public static SymmetricSecurityKey GetKey(IConfiguration cfg) =>
        new(Encoding.UTF8.GetBytes(cfg["Jwt:Key"] ?? throw new InvalidOperationException("Не задан Jwt:Key в user-secrets")));

    public static string Create(IConfiguration cfg, int userId, string role)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            }),
            Issuer = Issuer,
            Audience = Audience,
            Expires = DateTime.UtcNow.AddHours(8),
            SigningCredentials = new SigningCredentials(GetKey(cfg), SecurityAlgorithms.HmacSha256)
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
