using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace Ems.Api;

public sealed record TokenSettings(string Issuer, string Audience, SymmetricSecurityKey Key);

public sealed class Tokens(Database db, UserManager<Account> users, TokenSettings settings)
{
    public static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public async Task<object> Issue(Account user)
    {
        var claims = new List<Claim> { new("sub", user.Id), new("stamp", user.SecurityStamp!) };
        claims.AddRange((await users.GetRolesAsync(user)).Select(role => new Claim("role", role)));
        var expires = DateTime.UtcNow.AddMinutes(15);
        var jwt = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            expires: expires,
            signingCredentials: new SigningCredentials(settings.Key, SecurityAlgorithms.HmacSha256)
        );
        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        db.Sessions.Add(
            new Session
            {
                Hash = Hash(refresh),
                UserId = user.Id,
                SecurityStamp = user.SecurityStamp!,
                ExpiresUtc = DateTime.UtcNow.AddDays(7),
            }
        );
        await db.SaveChangesAsync();
        return new
        {
            accessToken = new JwtSecurityTokenHandler().WriteToken(jwt),
            refreshToken = refresh,
            expiresAt = expires,
        };
    }
}
