using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Client API authentifié — miroir d'APIClient.swift : Bearer JWT,
/// un renouvellement silencieux sur 401, enveloppe {resp} déballée.
public sealed class ApiClient
{
    private static readonly HttpClient Http = new(new HttpClientHandler())
    {
        Timeout = TimeSpan.FromSeconds(60),
    };

    private readonly AuthManager _auth;
    public ApiClient(AuthManager auth) => _auth = auth;

    public sealed class APIError : Exception
    {
        public int? StatusCode { get; }
        public APIError(string msg, int? code = null) : base(msg) { StatusCode = code; }
        public static readonly APIError NotAuthenticated = new("Session expirée — reconnectez-vous.");
        public static APIError Http(int code, string msg) => new($"Erreur {code} : {msg}", code);
        public static APIError Worker(string msg) => new(msg);
        public static readonly APIError BadResponse = new("Réponse invalide du serveur.");
    }

    /// Renvoie le payload `resp` décodé (le worker enveloppe tout dans {resp}).
    public async Task<JsonNode?> CallAsync(
        string path,
        string method = "POST",
        JsonObject? body = null,
        Dictionary<string, string>? extraHeaders = null,
        CancellationToken cancellationToken = default)
    {
        var session = _auth.Session ?? throw APIError.NotAuthenticated;
        var baseUrl = Config.MainWorkerBase(session.Username).TrimEnd('/') + "/";
        var token = session.Jwt;

        async Task<(int code, string text)> SendAsync(string t)
        {
            using var req = new HttpRequestMessage(new HttpMethod(method), baseUrl + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t);
            req.Headers.Accept.ParseAdd("application/json");
            if (extraHeaders != null)
                foreach (var (k, v) in extraHeaders) req.Headers.TryAddWithoutValidation(k, v);
            if (body != null && method is not "GET" and not "HEAD")
            {
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }
            using var resp = await Http.SendAsync(req, cancellationToken);
            return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(cancellationToken));
        }

        var (code, text) = await SendAsync(token);
        if (code == 401)
        {
            if (!await _auth.ExchangeAsync()) throw APIError.NotAuthenticated;
            token = _auth.Session?.Jwt ?? token;
            (code, text) = await SendAsync(token);
        }

        JsonNode? parsed;
        try { parsed = JsonNode.Parse(text); } catch { parsed = null; }
        if (code >= 400)
        {
            var err = J.Str(parsed, "error");
            throw APIError.Http(code, err);
        }
        var root = parsed as JsonObject ?? throw APIError.BadResponse;
        if (!root.TryGetPropertyValue("resp", out var respNode) || respNode == null)
            return root;
        if (respNode is JsonObject ro && J.Str(ro, "error") is { Length: > 0 } werr)
            throw APIError.Worker(werr);
        return respNode;
    }

    // MARK: - Helpers typés

    public async Task<JsonObject> TasksAsync(string action, JsonObject? payload = null) =>
        J.Dict(await CallAsync($"api/tasks/{action}", body: payload));

    public async Task<JsonObject> SubjectsAsync(string action, JsonObject? payload = null) =>
        J.Dict(await CallAsync($"api/subjects/{action}", body: payload));

    /// GET /api/ed/<sub> — lecture des miroirs ED filtrés, alimentés depuis l'appareil.
    public async Task<JsonObject> EdGetAsync(string subpath, Dictionary<string, string>? headers = null) =>
        J.Dict(await CallAsync($"api/ed/{subpath}", method: "GET", extraHeaders: headers));

    public async Task<JsonObject> EdPostAsync(string subpath, JsonObject payload) =>
        J.Dict(await CallAsync($"api/ed/{subpath}", body: payload));

    /// POST /api/learning/<action> — chapitres, flashcards, sessions learn.
    public async Task<JsonObject> LearningAsync(string action, JsonObject? payload = null) =>
        J.Dict(await CallAsync($"api/learning/{action}", body: payload));

    /// GET /api/dump — export complet de toutes les tables D1 (miroir offline).
    public async Task<JsonObject> DumpAsync() =>
        J.Dict(await CallAsync("api/dump", method: "GET"));

    // MARK: - Sections

    /// GET /api/settings/customization → {settings: {background_*, ...}}
    public async Task<JsonObject> CustomizationAsync()
    {
        var resp = J.Dict(await CallAsync("api/settings/customization", method: "GET"));
        return J.Dict(resp["settings"]);
    }

    public async Task SaveCustomizationAsync(JsonObject settings) =>
        _ = await CallAsync("api/settings/customization",
            body: new JsonObject { ["settings"] = settings.DeepClone() });

    public async Task<JsonObject> WorkspacePrefsAsync()
    {
        var resp = J.Dict(await CallAsync("api/settings/workspace", method: "GET"));
        return J.Dict(resp["prefs"]);
    }

    public async Task SaveWorkspacePrefAsync(string setting, JsonNode value) =>
        _ = await CallAsync("api/settings/workspace", body: new JsonObject
        {
            ["setting"] = setting,
            ["value"] = value.DeepClone(),
        });

    public async Task<List<JsonObject>> WebsitesAsync() =>
        J.Objects(J.Dict(await CallAsync("api/websites/", method: "GET"))["websites"]);

    public async Task<List<JsonObject>> WebsiteAddAsync(string name, string url) =>
        J.Objects(J.Dict(await CallAsync("api/websites/add",
            body: new JsonObject { ["name"] = name, ["url"] = url }))["websites"]);

    public async Task<List<JsonObject>> WebsiteUpdateAsync(string oldName, string newName, string newUrl) =>
        J.Objects(J.Dict(await CallAsync("api/websites/update",
            body: new JsonObject { ["oldName"] = oldName, ["newName"] = newName, ["newUrl"] = newUrl }))["websites"]);

    public async Task WebsiteDeleteAsync(string name) =>
        _ = await CallAsync($"api/websites/delete/{Uri.EscapeDataString(name)}", method: "DELETE");

    // MARK: - Fichiers (MEGA via /api/files/*)

    public sealed record FileItem(string Name, string Path, long Size, string Modified, bool IsFolder);

    /// GET /api/files/list/<path> — listing {files, folders, path}.
    public async Task<(List<FileItem> Files, List<FileItem> Folders)> FilesListAsync(string path = "")
    {
        var enc = Uri.EscapeDataString(path);
        var resp = J.Dict(await CallAsync($"api/files/list/{enc}", method: "GET"));
        List<FileItem> Items(string key, bool isFolder) =>
            J.Objects(resp[key]).Select(o => new FileItem(
                J.Str(o, "name"), J.Str(o, "path"), SizeOf(o), J.Str(o, "modified"), isFolder)).ToList();
        return (Items("files", false), Items("folders", true));

        static long SizeOf(JsonObject o)
        {
            var el = o["size"];
            if (el is JsonValue v)
            {
                if (v.TryGetValue<long>(out var l)) return l;
                if (v.TryGetValue<int>(out var i)) return i;
                if (v.TryGetValue<double>(out var d)) return (long)d;
            }
            return 0;
        }
    }

    /// GET /api/files/read/<path> — URL publique MEGA de téléchargement.
    public async Task<string> FileDownloadUrlAsync(string path)
    {
        var enc = Uri.EscapeDataString(path);
        var resp = J.Dict(await CallAsync($"api/files/read/{enc}", method: "GET"));
        var url = J.OptStr(resp, "url");
        if (url != null) return url;
        throw APIError.Worker(J.OptStr(resp, "error") ?? "Fichier introuvable");
    }

    public async Task FileDeleteAsync(string path)
    {
        var enc = Uri.EscapeDataString(path);
        _ = await CallAsync($"api/files/delete/{enc}", method: "DELETE");
    }

    public async Task FileRenameAsync(string oldPath, string newName) =>
        _ = await CallAsync("api/files/rename",
            body: new JsonObject { ["oldPath"] = oldPath, ["newName"] = newName });

    // MARK: - IA (via /api/ai/*)

    /// GET /api/ai/categories → {availableModels, categorizedModels}
    public async Task<JsonObject> AiCategoriesAsync() =>
        J.Dict(await CallAsync("api/ai/categories", method: "GET"));

    public sealed record AiReply(string Text, string? ConversationId);

    /// POST /api/ai/chat — {prompt, model, category, conversationId, ...}
    public async Task<AiReply> AiChatAsync(string prompt, string? model, string category, string? conversationId,
        CancellationToken cancellationToken = default)
    {
        var body = new JsonObject { ["prompt"] = prompt, ["category"] = category };
        if (!string.IsNullOrEmpty(model)) body["model"] = model;
        if (conversationId != null) body["conversationId"] = conversationId;
        var resp = J.Dict(await CallAsync("api/ai/chat", body: body, cancellationToken: cancellationToken));
        var result = J.Dict(resp["result"]);
        var text = J.Str(result, "response");
        var convId = J.OptStr(resp, "conversationId") ?? J.OptStr(result, "conversationId");
        return new AiReply(text, convId);
    }

    /// GET /api/ai/conversations — historique des chats (paginé).
    /// offset compte les pages depuis les plus récentes, comme sur le site.
    public async Task<(List<JsonObject> Items, bool HasMore)> AiConversationsAsync(int offset = 0, int limit = 100)
    {
        var resp = J.Dict(await CallAsync($"api/ai/conversations?offset={offset}&limit={limit}", method: "GET"));
        var list = J.Objects(resp["conversations"]);
        if (list.Count == 0) list = J.Objects(resp["items"]);
        if (list.Count == 0) list = J.Objects(resp["history"]);
        var hasMore = resp["hasMore"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        return (list, hasMore);
    }

    /// GET /api/ai/conversations/<id> — transcript complet.
    public async Task<List<JsonObject>> AiConversationAsync(string id)
    {
        var resp = J.Dict(await CallAsync($"api/ai/conversations/{id}", method: "GET"));
        var list = J.Objects(resp["messages"]);
        if (list.Count == 0) list = J.Objects(resp["conversation"]);
        return list;
    }

    /// DELETE /api/ai/conversations/<id> — supprime les logs gateway.
    public async Task AiConversationDeleteAsync(string id) =>
        _ = await CallAsync($"api/ai/conversations/{id}", method: "DELETE");

    /// POST /api/ai/conversations/<id>/truncate — supprime le message ciblé
    /// (role+content) et tout ce qui suit (édition de prompt / arrêt).
    public async Task AiTruncateConversationAsync(string id, string role, string content)
    {
        var body = new JsonObject { ["role"] = role, ["content"] = content };
        _ = await CallAsync($"api/ai/conversations/{id}/truncate", body: body);
    }

    // MARK: - Outils

    public async Task<List<JsonObject>> CalcHistoryAsync()
    {
        var resp = J.Dict(await CallAsync("api/tools/calcul-history", method: "GET"));
        return J.Objects(resp["history"]);
    }

    public async Task CalcHistoryAddAsync(string calculation, string result) =>
        _ = await CallAsync("api/tools/calcul-history",
            body: new JsonObject { ["calculation"] = calculation, ["result"] = result });

    /// POST /api/tools/convert {type, value, from, to} → résultat
    public async Task<string> ConvertAsync(string type, double value, string from, string to)
    {
        var resp = J.Dict(await CallAsync("api/tools/convert",
            body: new JsonObject { ["type"] = type, ["value"] = value, ["from"] = from, ["to"] = to }));
        var inner = resp["result"];
        if (inner is JsonObject io) return J.Str(io, "result");
        if (inner is JsonValue v && v.TryGetValue<string>(out var s)) return s ?? "";
        return J.Str(resp, "result");
    }
}
