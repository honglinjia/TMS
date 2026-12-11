using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace TMS.Application;

/// <summary>
/// 轻量 JWT（HS256）签发与校验，避免引入额外 NuGet 依赖。
/// 生产应替换为 ABP Identity + 非对称签名与集中密钥管理；本期为演示级鉴权基础设施。
/// </summary>
public class JwtTokenService
{
    private readonly byte[] key;
    private readonly int minutes;
    private readonly bool requireJwt;
    private static readonly JsonSerializerOptions JsonOpt = new() { PropertyNameCaseInsensitive = true };

    public JwtTokenService(IConfiguration configuration)
    {
        var secret = configuration["TmsAuth:Secret"] ?? "tms-demo-secret-change-me-in-production";
        key = Encoding.UTF8.GetBytes(secret);
        minutes = int.TryParse(configuration["TmsAuth:Minutes"], out var m) ? m : 480;
        requireJwt = bool.TryParse(configuration["TmsAuth:RequireJwt"], out var r) && r;
    }

    public bool RequireJwt => requireJwt;

    public string Create(string userName, string role, Guid? carrierId, Guid? vehicleId)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload = B64(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            sub = userName, role, carrierId, vehicleId, iat = now, exp = now + minutes * 60L
        })));
        var signing = header + "." + payload;
        var sig = B64(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(signing)));
        return signing + "." + sig;
    }

    /// <summary>校验签名与有效期，成功返回用户名；失败返回 null。</summary>
    public string? Validate(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 3) return null;
        try
        {
            var expected = B64(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(parts[0] + "." + parts[1])));
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts[2])))
                return null;
            var json = JsonDocument.Parse(Unb64(parts[1]));
            var root = json.RootElement;
            if (root.TryGetProperty("exp", out var exp) && exp.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                return null;
            return root.TryGetProperty("sub", out var sub) ? sub.GetString() : null;
        }
        catch { return null; }
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Unb64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
