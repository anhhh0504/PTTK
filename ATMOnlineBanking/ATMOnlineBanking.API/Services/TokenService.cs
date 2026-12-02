using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ATMOnlineBanking.API.Models;
using Microsoft.IdentityModel.Tokens;

namespace ATMOnlineBanking.API.Services;

public static class SecurityHelper
{
    public static string HashSecret(string plainText)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(plainText, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool VerifySecret(string plainText, string storedHash)
    {
        var parts = storedHash.Split('.');
        if (parts.Length != 2) return false;
        var salt = Convert.FromBase64String(parts[0]);
        var expectedHash = Convert.FromBase64String(parts[1]);
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(plainText, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    public static string MaskCardNumber(string cardNumber)
    {
        if (string.IsNullOrEmpty(cardNumber) || cardNumber.Length < 8) return cardNumber;
        return $"{cardNumber[..4]} **** **** {cardNumber[^4..]}";
    }

    public static string GenerateCode(string prefix)
    {
        var random = RandomNumberGenerator.GetInt32(1000, 9999);
        return $"{prefix}{DateTime.UtcNow:yyyyMMddHHmmss}{random}";
    }
}

public class TokenService
{
    private readonly IConfiguration _config;

    public TokenService(IConfiguration config)
    {
        _config = config;
    }

    public (string Token, DateTime ExpiresAt) GenerateToken(User user)
    {
        var key = _config["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key chưa được cấu hình.");
        var issuer = _config["Jwt:Issuer"] ?? "ATMOnlineBanking";
        var audience = _config["Jwt:Audience"] ?? "ATMOnlineBankingClients";
        var expiryHours = int.TryParse(_config["Jwt:ExpiryHours"], out var h) ? h : 12;

        var expiresAt = DateTime.UtcNow.AddHours(expiryHours);
        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("fullName", user.FullName)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials
        );

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        var key = _config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(key)) return null;

        var tokenHandler = new JwtSecurityTokenHandler();
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = _config["Jwt:Issuer"] ?? "ATMOnlineBanking",
            ValidAudience = _config["Jwt:Audience"] ?? "ATMOnlineBankingClients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        return tokenHandler.ValidateToken(token, parameters, out _);
    }
}
