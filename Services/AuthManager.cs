using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Session — miroir d'AuthManager.swift : JWT (1h) + one-time refresh token
/// (30 jours, rotatif à usage unique) renouvelé via /api/auth/exchange.
public sealed class AuthManager
{
    public sealed record Session(string Username, string Jwt, string OneTimeToken, long JwtExpMs);

    private static readonly string StoreDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumaris");
    private static readonly string StoreFile = Path.Combine(StoreDir, "session.json");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public event EventHandler<Session?>? SessionChanged;

    private Session? _session;
    public Session? Session => _session;
    public bool IsAuthenticated => _session != null;

    public AuthManager()
    {
        _session = Load();
        SessionChanged?.Invoke(this, _session);
    }

    private static Session? Load()
    {
        try
        {
            if (!File.Exists(StoreFile)) return null;
            var node = JsonNode.Parse(File.ReadAllText(StoreFile)) as JsonObject;
            if (node == null) return null;
            var u = J.Str(node, "username"); var j = J.Str(node, "jwt");
            var ott = J.Str(node, "oneTimeToken");
            var exp = node["jwtExp"] is JsonValue v && v.TryGetValue<long>(out var l) ? l : 0L;
            return u.Length == 0 || j.Length == 0 || ott.Length == 0 ? null
                : new Session(u, j, ott, exp);
        }
        catch { return null; }
    }

    private void Save(Session s)
    {
        Directory.CreateDirectory(StoreDir);
        var node = new JsonObject
        {
            ["username"] = s.Username, ["jwt"] = s.Jwt,
            ["oneTimeToken"] = s.OneTimeToken, ["jwtExp"] = s.JwtExpMs,
        };
        File.WriteAllText(StoreFile, node.ToJsonString());
    }

    public bool IsJwtValid(Session s) => s.Jwt.Length > 0 && s.JwtExpMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 30_000;

    private static long JwtExpMs(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2) return NowMs() + 3_600_000;
            var payload = System.Text.Encoding.UTF8.GetString(
                Convert.FromBase64String(parts[1].Replace('-', '+').Replace('_', '/') +
                    new string('=', (4 - parts[1].Length % 4) % 4)));
            var exp = JsonNode.Parse(payload)?["exp"]?.GetValue<double>();
            return exp.HasValue ? (long)(exp.Value * 1000) : NowMs() + 3_600_000;
        }
        catch { return NowMs() + 3_600_000; }
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public sealed class AuthError : Exception
    {
        public static readonly AuthError BadCredentials = new("Identifiants incorrects");
    }

    // MARK: - Login (authentication-client-worker)

    /// POST /api/login — le worker ne répond jamais en cas d'échec →
    /// timeout/erreur HTTP = mauvais identifiants (comme le web).
    public async Task LoginAsync(string username, string password)
    {
        var url = $"{Config.AuthWorkerBase(username)}/api/login";
        JsonObject payload;
        try
        {
            var resp = await Http.PostAsJsonAsync(url, new JsonObject
            {
                ["username"] = username, ["password"] = password, ["appKey"] = Config.AppLoginKey,
            });
            if (!resp.IsSuccessStatusCode) throw AuthError.BadCredentials;
            payload = JsonNode.Parse(await resp.Content.ReadAsStringAsync()) as JsonObject
                ?? throw AuthError.BadCredentials;
        }
        catch (AuthError) { throw; }
        catch { throw AuthError.BadCredentials; }

        var jwt = J.Str(payload, "jwt");
        var ott = J.Str(payload, "oneTimeToken");
        if (jwt.Length == 0 || ott.Length == 0) throw AuthError.BadCredentials;

        var s = new Session(username, jwt, ott, JwtExpMs(jwt));
        _session = s; Save(s);
        SessionChanged?.Invoke(this, s);
        await ExchangeAsync(); // JWT frais + one-time token rotatif
    }

    // MARK: - Exchange / renouvellement

    /// POST /api/auth/exchange {username, oneTimeToken} → JWT frais.
    public async Task<bool> ExchangeAsync()
    {
        var s = _session;
        if (s == null) return false;
        try
        {
            var url = $"{Config.MainWorkerBase(s.Username)}/api/auth/exchange";
            var resp = await Http.PostAsJsonAsync(url, new JsonObject
            {
                ["username"] = s.Username, ["oneTimeToken"] = s.OneTimeToken,
            });
            if (!resp.IsSuccessStatusCode) return false;
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync()) as JsonObject;
            if (obj == null || !J.Bool(obj, "valid")) return false;
            var newJwt = J.Str(obj, "jwt"); var newOtt = J.Str(obj, "oneTimeToken");
            if (newJwt.Length == 0 || newOtt.Length == 0) return false;
            var ns = new Session(s.Username, newJwt, newOtt, JwtExpMs(newJwt));
            _session = ns; Save(ns);
            SessionChanged?.Invoke(this, ns);
            return true;
        }
        catch { return false; }
    }

    public void SignOut()
    {
        _session = null;
        try { if (File.Exists(StoreFile)) File.Delete(StoreFile); } catch { }
        SessionChanged?.Invoke(this, null);
    }
}
