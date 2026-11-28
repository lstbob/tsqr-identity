using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Identity.IntegrationTests;

public static class TestTokens
{
    public const string Issuer = "tsqr-autheo";
    public const string Audience = "tsqr-identity";
    public const string KeyId = "tsqr-autheo-v1";

    private static readonly RSA SigningKey = RSA.Create(2048);
    private static readonly RSA OtherKey = RSA.Create(2048);

    public static string PublicKeyBase64 { get; } =
        Convert.ToBase64String(Encoding.UTF8.GetBytes(SigningKey.ExportSubjectPublicKeyInfoPem()));

    public static string Create(Guid sub, params string[] permissions)
        => Build(sub, permissions, role: null, SigningKey, Audience, TimeSpan.FromHours(1));

    public static string CreateWithoutPermissions(Guid sub)
        => Build(sub, [], role: null, SigningKey, Audience, TimeSpan.FromHours(1));

    public static string CreateWithRole(Guid sub, string role)
        => Build(sub, [], role, SigningKey, Audience, TimeSpan.FromHours(1));

    public static string CreateExpired(Guid sub, params string[] permissions)
        => Build(sub, permissions, role: null, SigningKey, Audience, TimeSpan.FromHours(-1));

    public static string CreateWithWrongAudience(Guid sub, params string[] permissions)
        => Build(sub, permissions, role: null, SigningKey, "tsqr-gateway", TimeSpan.FromHours(1));

    public static string CreateSignedByOtherKey(Guid sub, params string[] permissions)
        => Build(sub, permissions, role: null, OtherKey, Audience, TimeSpan.FromHours(1));

    public static string CreateSymmetric(Guid sub, params string[] permissions)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef"))
        {
            KeyId = KeyId,
        };
        return Build(
            sub,
            permissions,
            role: null,
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Audience,
            TimeSpan.FromHours(1));
    }

    private static string Build(
        Guid sub,
        string[] permissions,
        string? role,
        RSA key,
        string audience,
        TimeSpan lifetime)
        => Build(
            sub,
            permissions,
            role,
            new SigningCredentials(new RsaSecurityKey(key) { KeyId = KeyId }, SecurityAlgorithms.RsaSha256),
            audience,
            lifetime);

    private static string Build(
        Guid sub,
        string[] permissions,
        string? role,
        SigningCredentials credentials,
        string audience,
        TimeSpan lifetime)
    {
        var now = DateTime.UtcNow;
        var claims = new Dictionary<string, object> { ["sub"] = sub.ToString() };
        if (permissions.Length > 0)
            claims["permission"] = permissions.ToList();
        if (role is not null)
            claims["role"] = role;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = lifetime > TimeSpan.Zero ? now : now + lifetime - TimeSpan.FromHours(1),
            NotBefore = lifetime > TimeSpan.Zero ? now : now + lifetime - TimeSpan.FromHours(1),
            Expires = now + lifetime,
            SigningCredentials = credentials,
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
