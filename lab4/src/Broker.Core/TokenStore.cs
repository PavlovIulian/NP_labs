using System.Text.Json;
namespace Broker.Core;

public record TokenInfo(string Token, string Publisher, List<string> Topics);

// public enum AuthResult { Ok, Unathenticated, Forbidden}
public enum AuthResult { Ok, Unauthenticated, Forbidden }

public class TokenStore
{
    private readonly Dictionary<string, TokenInfo> _tokens;

    public TokenStore(string path)
    {
        var json = File.ReadAllText(path);
        // var options = new JsonSerializerOptions(JsonSerializerDefaults.Wev);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        // var list = JsonSerializer.Deserialize<list<TokenInfo>>(json, options) ?? new();
        var list = JsonSerializer.Deserialize<List<TokenInfo>>(json, options) ?? new();
        _tokens = list.ToDictionary(t => t.Token);
    }

    public AuthResult Check(string? authorization, string topic, out TokenInfo? info)
    {
        info = null;
        if (authorization is null || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            // return AuthResult.Unathenticated;
            return AuthResult.Unauthenticated;

        // var TokenInfo = authorization.Substring("Bearer ".Length).Trim();
        var token = authorization.Substring("Bearer ".Length).Trim();
        if (!_tokens.TryGetValue(token, out info))
            // return AuthResult.Unathenticated;
            return AuthResult.Unauthenticated;

        return info.Topics.Contains(topic) ? AuthResult.Ok : AuthResult.Forbidden;
    }
}
