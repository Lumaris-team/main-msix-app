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
            if (!await _auth.ExchangeAsync(token)) throw APIError.NotAuthenticated;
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

    public async Task<List<JsonObject>> SubjectGraphsAsync(int subjectId)
    {
        var result = await SubjectsAsync("graphs/list", new JsonObject { ["subject_id"] = subjectId });
        return J.Objects(result["graphs"]);
    }

    public async Task<JsonObject> SubjectGraphSaveAsync(int subjectId, string? id, string? revision, JsonObject document)
    {
        var payload = new JsonObject { ["subject_id"] = subjectId, ["document"] = document.DeepClone() };
        if (!string.IsNullOrEmpty(id)) payload["id"] = id;
        if (!string.IsNullOrEmpty(revision)) payload["revision"] = revision;
        return await SubjectsAsync("graphs/save", payload);
    }

    public async Task<JsonObject> SubjectGraphDeleteAsync(int subjectId, string id, string revision) =>
        await SubjectsAsync("graphs/delete", new JsonObject { ["subject_id"] = subjectId, ["id"] = id, ["revision"] = revision });

    /// GET /api/ed/<sub> — lecture des miroirs ED filtrés, alimentés depuis l'appareil.
    public async Task<JsonObject> EdGetAsync(string subpath, Dictionary<string, string>? headers = null) =>
        J.Dict(await CallAsync($"api/ed/{subpath}", method: "GET", extraHeaders: headers));

    public async Task<JsonObject> EdPostAsync(string subpath, JsonObject payload) =>
        J.Dict(await CallAsync($"api/ed/{subpath}", body: payload));

    /// Écrit une note Lumaris uniquement dans le miroir D1.
    public async Task<JsonObject> EdMarkSaveAsync(string action, JsonObject fields, int markId = 0)
    {
        var body = (JsonObject)fields.DeepClone();
        body["action"] = action;
        if (markId > 0) body["mark_id"] = markId;
        return await EdPostAsync("marks", body);
    }

    /// Windows ne se connecte pas à ÉcoleDirecte directement : l'état choisi
    /// est mis en file et sera envoyé lors de la prochaine synchronisation iPhone.
    public async Task QueueEdHomeworkDoneAsync(string id, bool done) =>
        _ = await EdPostAsync("homeworks/queue-done", new JsonObject { ["id"] = id, ["done"] = done });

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

    public async Task<JsonObject> ServerDiagnosticsAsync() =>
        J.Dict(await CallAsync("api/settings/server/diagnostics", method: "GET"));

    public async Task<JsonObject> ServerActionAsync(string action) =>
        J.Dict(await CallAsync("api/settings/server/action", body: new JsonObject { ["action"] = action }));

    public async Task<JsonObject> SettingsStatsAsync() =>
        J.Dict(await CallAsync("api/settings/stats", method: "GET"));

    public async Task<JsonObject> AccountAsync() =>
        J.Dict(await CallAsync("api/settings/account", method: "GET"));

    public async Task<JsonObject> SaveAccountProfileAsync(string firstName, string lastName) =>
        J.Dict(await CallAsync("api/settings/account/profile", method: "PUT", body: new JsonObject
        {
            ["first_name"] = firstName, ["last_name"] = lastName,
        }));

    public async Task<JsonObject> AccountNotificationAsync(string action, string? id = null, bool all = false)
    {
        var body = new JsonObject();
        if (id != null) body["id"] = id;
        if (all) body["all"] = true;
        return J.Dict(await CallAsync("api/settings/account/notifications" + (action == "read" ? "/read" : ""),
            method: action == "delete" ? "DELETE" : "POST", body: body));
    }

    public async Task<JsonObject> AccountLoginsAsync(string? cursor = null, int limit = 20) =>
        J.Dict(await CallAsync("api/settings/account/logins", body: new JsonObject
        {
            ["cursor"] = cursor, ["limit"] = Math.Clamp(limit, 1, 50),
        }));

    public async Task<JsonObject> ChangeAccountPasswordAsync(string current, string next) =>
        J.Dict(await CallAsync("api/settings/account/password", body: new JsonObject
        {
            ["current"] = current, ["next"] = next,
        }));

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

    public async Task FileCreateFolderAsync(string relativePath) =>
        _ = await CallAsync("api/files/folder", body: new JsonObject { ["relativePath"] = relativePath });

    /// Upload MEGA en flux brut pour éviter de charger le fichier entier en mémoire.
    public async Task FileUploadAsync(string localPath, string relativePath, CancellationToken cancellationToken = default)
    {
        var info = new FileInfo(localPath);
        var session = _auth.Session ?? throw APIError.NotAuthenticated;
        var target = Config.MainWorkerBase(session.Username).TrimEnd('/') + "/api/files/upload-stream?path=" + Uri.EscapeDataString(relativePath);

        async Task<(int Code, string Text)> SendAsync(string jwt)
        {
            await using var stream = File.OpenRead(localPath);
            using var request = new HttpRequestMessage(HttpMethod.Post, target);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.TryAddWithoutValidation("X-File-Size", info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Content = new StreamContent(stream);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            request.Content.Headers.ContentLength = info.Length;
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        }

        var jwt = session.Jwt;
        var (code, text) = await SendAsync(jwt);
        if (code == 401)
        {
            if (!await _auth.ExchangeAsync(jwt)) throw APIError.NotAuthenticated;
            jwt = _auth.Session?.Jwt ?? throw APIError.NotAuthenticated;
            (code, text) = await SendAsync(jwt);
        }
        JsonNode? parsed;
        try { parsed = JsonNode.Parse(text); } catch { parsed = null; }
        if (code >= 400) throw APIError.Http(code, J.Str(parsed, "error"));
        var root = parsed as JsonObject ?? throw APIError.BadResponse;
        if (root["resp"] is JsonObject inner && J.Str(inner, "error") is { Length: > 0 } error)
            throw APIError.Worker(error);
    }

    // MARK: - IA (via /api/ai/*)

    /// GET /api/ai/categories → {availableModels, categorizedModels}
    public async Task<JsonObject> AiCategoriesAsync() =>
        J.Dict(await CallAsync("api/ai/categories", method: "GET"));

    /// GET /api/ai/limits — account usage recorded by the AI gateway.
    public async Task<JsonObject> AiLimitsAsync() =>
        J.Dict(await CallAsync("api/ai/limits", method: "GET"));

    public async Task<List<JsonObject>> AiModelsAsync(string provider) =>
        J.Objects(J.Dict(await CallAsync($"api/settings/ai-models?provider={Uri.EscapeDataString(provider)}", method: "GET"))["models"]);

    public sealed record AiReply(string Text, string? ConversationId);

    /// POST /api/ai/chat — {prompt, model, category, conversationId, ...}
    public async Task<AiReply> AiChatAsync(string prompt, string? model, string category, string? conversationId,
        JsonObject? preferences = null, CancellationToken cancellationToken = default, string? conversationName = null)
    {
        var body = new JsonObject { ["prompt"] = prompt, ["category"] = category };
        if (!string.IsNullOrEmpty(model)) body["model"] = model;
        if (conversationId != null) body["conversationId"] = conversationId;
        if (!string.IsNullOrWhiteSpace(conversationName)) body["conversationName"] = conversationName;
        if (preferences != null) body["preferences"] = preferences.DeepClone();
        var resp = J.Dict(await CallAsync("api/ai/chat", body: body, cancellationToken: cancellationToken));
        var result = J.Dict(resp["result"]);
        var text = J.Str(result, "response");
        var convId = J.OptStr(resp, "conversationId") ?? J.OptStr(result, "conversationId");
        return new AiReply(text, convId);
    }

    public async Task<string> TranslateAsync(string text, string source, string target, bool preserveTechnical = true)
    {
        var response = J.Dict(await CallAsync("api/ai/translate", body: new JsonObject
        {
            ["text"] = text, ["source"] = source, ["target"] = target,
            ["preserveTechnical"] = preserveTechnical,
        }));
        foreach (var key in new[] { "translation", "response", "content" })
            if (J.OptStr(response, key) is { Length: > 0 } value) return value;
        return J.Str(J.Dict(response["result"]), "translation");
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

    // MARK: - Luma

    public async Task<JsonObject> LumaTurnAsync(string text, string writePolicy = "confirm_written", string initiative = "balanced", string? conversationId = null, string? conversationName = "Luma")
    {
        var body = new JsonObject { ["text"] = text, ["write_policy"] = writePolicy, ["initiative"] = initiative };
        if (!string.IsNullOrWhiteSpace(conversationId)) body["conversation_id"] = conversationId;
        if (conversationName != null) body["conversation_name"] = conversationName;
        return J.Dict(await CallAsync("api/luma/turn", body: body));
    }

    public async Task<byte[]> LumaSpeakAsync(string text)
    {
        var response = J.Dict(await CallAsync("api/luma/speak", body: new JsonObject { ["text"] = text }));
        var encoded = J.Str(response, "audio");
        var comma = encoded.IndexOf(',');
        if (encoded.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma >= 0)
            encoded = encoded[(comma + 1)..];
        if (encoded.Length == 0) throw new InvalidOperationException("La voix de Luma est indisponible.");
        try { return Convert.FromBase64String(encoded); }
        catch (FormatException) { throw new InvalidOperationException("Le fichier vocal de Luma est illisible."); }
    }

    public async Task<List<JsonObject>> LumaHistoryAsync() =>
        J.Objects(J.Dict(await CallAsync("api/luma/history", method: "GET"))["messages"]);

    public async Task<List<JsonObject>> LumaConversationsAsync() =>
        J.Objects(J.Dict(await CallAsync("api/luma/conversations", method: "GET"))["conversations"]);

    public async Task<List<JsonObject>> LumaConversationAsync(string id) =>
        J.Objects(J.Dict(await CallAsync($"api/luma/conversations/{Uri.EscapeDataString(id)}", method: "GET"))["messages"]);

    public async Task<JsonObject> LumaConfirmAsync(string id, bool confirm) =>
        J.Dict(await CallAsync("api/luma/confirm", body: new JsonObject { ["id"] = id, ["confirm"] = confirm }));

    public async Task LumaResetAsync(string? conversationId = null)
    {
        var body = new JsonObject();
        if (!string.IsNullOrWhiteSpace(conversationId)) body["conversation_id"] = conversationId;
        _ = await CallAsync("api/luma/reset", body: body);
    }

    public async Task<JsonObject> CreateQuizAsync(JsonObject payload) =>
        J.Dict(await CallAsync("api/quiz/create", body: (JsonObject)payload.DeepClone()));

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
