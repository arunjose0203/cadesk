using System.Net;
using System.Security.Claims;
using CaDesk.Api.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CaDesk.Api.Ops;

/// <summary>Configuration for the isolated CaDesk Operator Console (/ops, /api/ops/*).</summary>
public sealed class OpsOptions
{
    public const string SectionName = "Ops";

    /// <summary>
    /// Comma-separated CIDRs or single IPs (e.g. "203.0.113.10/32, 10.20.0.0/16").
    /// Outside Development/Testing, an empty list fails CLOSED (all /api/ops/* requests receive 403).
    /// </summary>
    public string? AllowedCidrs { get; init; }

    public int AccessTokenMinutes { get; init; } = 30;
    public int MfaPendingMinutes { get; init; } = 5;
}

/// <summary>
/// Enforces CIDR allow-listing on /api/ops/*.
/// Fails closed in Production/Staging if no CIDRs are configured; in Development/Testing without explicit
/// CIDRs, only loopback/TestServer local callers are allowed. When AllowedCidrs is configured, it is strictly enforced everywhere.
/// </summary>
public sealed class OpsIpAllowlist
{
    private readonly IReadOnlyList<IPNetwork> _networks;
    private readonly bool _hasConfiguredCidrs;
    private readonly bool _isLocalDevOrTest;

    public OpsIpAllowlist(IConfiguration config, IHostEnvironment env)
    {
        var rawTokens = new List<string>();
        var scalar = config[$"{OpsOptions.SectionName}:{nameof(OpsOptions.AllowedCidrs)}"];
        if (!string.IsNullOrWhiteSpace(scalar))
            rawTokens.AddRange(scalar.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        foreach (var child in config.GetSection($"{OpsOptions.SectionName}:{nameof(OpsOptions.AllowedCidrs)}").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(child.Value))
                rawTokens.Add(child.Value.Trim());
        }

        _hasConfiguredCidrs = rawTokens.Count > 0;
        _networks = ParseCidrs(rawTokens);
        _isLocalDevOrTest = env.IsDevelopment() || env.IsEnvironment("Testing");
    }

    public static IReadOnlyList<IPNetwork> ParseCidrs(IEnumerable<string> cidrs)
    {
        var list = new List<IPNetwork>();
        foreach (var raw in cidrs)
        {
            var token = raw.Trim();
            if (token.Length == 0) continue;

            if (IPNetwork.TryParse(token, out var net))
            {
                list.Add(Normalize(net));
            }
            else if (IPAddress.TryParse(token, out var single))
            {
                var normalized = single.IsIPv4MappedToIPv6 ? single.MapToIPv4() : single;
                var prefix = normalized.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
                list.Add(new IPNetwork(normalized, prefix));
            }
        }
        return list;
    }

    public bool IsAllowed(IPAddress? remoteIp)
    {
        if (!_hasConfiguredCidrs)
            return _isLocalDevOrTest && (remoteIp is null || IPAddress.IsLoopback(remoteIp));

        if (remoteIp is null || _networks.Count == 0) return false;

        var candidate = remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp;
        foreach (var network in _networks)
        {
            if (network.Contains(candidate)) return true;
        }
        return false;
    }

    private static IPNetwork Normalize(IPNetwork network)
    {
        if (!network.BaseAddress.IsIPv4MappedToIPv6) return network;
        var v4 = network.BaseAddress.MapToIPv4();
        var prefix = Math.Clamp(network.PrefixLength - 96, 0, 32);
        return new IPNetwork(v4, prefix);
    }
}

public sealed record OpsIdentity(Guid OperatorId, string Email, string Name);

/// <summary>
/// Separate token issuer & validator for platform operators.
/// Uses distinct audiences ("cadesk-ops" and "cadesk-ops-mfa") so firm tokens ("cadesk-api")
/// cannot call /api/ops/* and operator tokens cannot impersonate tenant users.
/// </summary>
public sealed class OpsTokenIssuer(JwtOptions jwt, OpsOptions opsOptions, TimeProvider clock)
{
    public const string OpsAudience = "cadesk-ops";
    public const string OpsMfaPendingAudience = "cadesk-ops-mfa";
    public const string PurposeSetupMfa = "ops_mfa_setup";
    public const string PurposeVerifyMfa = "ops_mfa";

    private static readonly JsonWebTokenHandler Handler = new() { MapInboundClaims = false };

    public string IssueSession(Guid operatorId, string email, string name) =>
        CreateToken(OpsAudience, TimeSpan.FromMinutes(Math.Clamp(opsOptions.AccessTokenMinutes, 5, 120)), new Dictionary<string, object>
        {
            [AppClaims.Subject] = operatorId.ToString(),
            [JwtRegisteredClaimNames.Email] = email,
            ["name"] = name,
            ["role"] = "platform_operator"
        });

    public string IssueMfaPending(Guid operatorId, string email, bool setupRequired) =>
        CreateToken(OpsMfaPendingAudience, TimeSpan.FromMinutes(Math.Clamp(opsOptions.MfaPendingMinutes, 2, 15)), new Dictionary<string, object>
        {
            [AppClaims.Subject] = operatorId.ToString(),
            [JwtRegisteredClaimNames.Email] = email,
            ["purpose"] = setupRequired ? PurposeSetupMfa : PurposeVerifyMfa
        });

    public async Task<(OpsIdentity? Identity, string? Purpose)> ValidateAsync(string token, string expectedAudience)
    {
        if (string.IsNullOrWhiteSpace(token)) return (null, null);

        var result = await Handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = expectedAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwt.Key(),
            ValidateLifetime = false // checked explicitly below against TimeProvider
        });

        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwtToken) return (null, null);

        var now = clock.GetUtcNow().UtcDateTime;
        if (jwtToken.ValidFrom > now.AddMinutes(1) || jwtToken.ValidTo <= now)
            return (null, null);

        var sub = result.Claims.TryGetValue(AppClaims.Subject, out var subVal) ? subVal?.ToString() : null;
        if (!Guid.TryParse(sub, out var opId)) return (null, null);

        var email = result.Claims.TryGetValue(JwtRegisteredClaimNames.Email, out var emailVal) ? emailVal?.ToString() ?? "" : "";
        var name = result.Claims.TryGetValue("name", out var nameVal) ? nameVal?.ToString() ?? "" : "";
        var purpose = result.Claims.TryGetValue("purpose", out var purposeVal) ? purposeVal?.ToString() : null;
        return (new OpsIdentity(opId, email, name), purpose);
    }

    private string CreateToken(string audience, TimeSpan lifetime, Dictionary<string, object> claims)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = audience,
            Claims = claims,
            NotBefore = now,
            IssuedAt = now,
            Expires = now.Add(lifetime),
            SigningCredentials = new SigningCredentials(jwt.Key(), SecurityAlgorithms.HmacSha256)
        });
    }
}
