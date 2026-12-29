using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Windows.Security.Credentials;

namespace Lumaris.Services;

/// Session — miroir d'AuthManager.swift : JWT (1h) + one-time refresh token
/// (30 jours, rotatif à usage unique) renouvelé via /api/auth/exchange.
public sealed class AuthManager
{
    public sealed record Session(string Username, string Jwt, string OneTimeToken, long JwtExpMs, string Role = "student")
    {
        public bool IsParent => Role == "parent";
    }

    private static readonly string StoreDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumaris");
    private static readonly string StoreFile = Path.Combine(StoreDir, "session.json");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly PasswordVault Vault = new();
    private const string VaultResource = "Lumaris.Session";
    private readonly SemaphoreSlim _exchangeGate = new(1, 1);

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
            var stored = FindCredentials().FirstOrDefault();
            if (stored != null)
            {
                stored.RetrievePassword();
                return JsonSerializer.Deserialize<Session>(stored.Password, JsonOpts);
            }

            // Migrate old plaintext sessions once, then remove the file.
            if (!File.Exists(StoreFile)) return null;
            var legacy = JsonSerializer.Deserialize<Session>(File.ReadAllText(StoreFile), JsonOpts);
            if (legacy == null || string.IsNullOrWhiteSpace(legacy.Jwt) || string.IsNullOrWhiteSpace(legacy.OneTimeToken))
                return null;
            Vault.Add(new PasswordCredential(VaultResource, legacy.Username, JsonSerializer.Serialize(legacy)));
            File.Delete(StoreFile);
            return legacy;
        }
        catch { return null; }
    }

    private static PasswordCredential[] FindCredentials()
    {
        try { return Vault.FindAllByResource(VaultResource).ToArray(); }
        catch { return Array.Empty<PasswordCredential>(); }
    }

    private void Save(Session s)
    {
        foreach (var old in FindCredentials())
        {
            try { Vault.Remove(old); } catch { }
        }
        Vault.Add(new PasswordCredential(VaultResource, s.Username, JsonSerializer.Serialize(s)));
        try { if (File.Exists(StoreFile)) File.Delete(StoreFile); } catch { }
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

    private static string RoleFromJwt(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2) return "student";
            var raw = parts[1].Replace('-', '+').Replace('_', '/');
            raw += new string('=', (4 - raw.Length % 4) % 4);
            var payload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(raw));
            var role = JsonNode.Parse(payload)?["role"]?.GetValue<string>();
            return role == "parent" ? "parent" : "student";
        }
        catch { return "student"; }
    }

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

        var s = new Session(username, jwt, ott, JwtExpMs(jwt), RoleFromJwt(jwt));
        _session = s; Save(s);
        SessionChanged?.Invoke(this, s);
        await ExchangeAsync(force: true); // JWT frais + one-time token rotatif
    }

    // MARK: - Exchange / renouvellement

    /// POST /api/auth/exchange {username, oneTimeToken} → JWT frais.
    public async Task<bool> ExchangeAsync(string? rejectedJwt = null, bool force = false)
    {
        await _exchangeGate.WaitAsync();
        try
        {
            var s = _session;
            if (s == null) return false;
            // Another request may already have rotated the one-time token.
            if (!force && rejectedJwt != null && s.Jwt != rejectedJwt && IsJwtValid(s)) return true;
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
            var ns = new Session(s.Username, newJwt, newOtt, JwtExpMs(newJwt), RoleFromJwt(newJwt));
            _session = ns; Save(ns);
            SessionChanged?.Invoke(this, ns);
            return true;
        }
        catch { return false; }
        finally { _exchangeGate.Release(); }
    }

    public void SignOut()
    {
        _session = null;
        try
        {
            foreach (var credential in FindCredentials())
                Vault.Remove(credential);
        }
        catch { }
        try { if (File.Exists(StoreFile)) File.Delete(StoreFile); } catch { }
        SessionChanged?.Invoke(this, null);
    }
}
