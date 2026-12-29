using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Store workspace — miroir de WorkspaceStore.swift / loadAll() :
/// tables de tâches + matières/chapitres + métadonnées de lookup.
public sealed class Store
{
    public static readonly string[] TableOrder =
        { "tasks", "repeat_tasks", "events", "repeat_events", "trash_tasks", "trash_events" };

    private readonly ApiClient _api;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly string _mirrorDir;
    public Store(ApiClient api)
    {
        _api = api;
        _mirrorDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumarisDB");
    }

    public Dictionary<string, List<JsonObject>> Tables { get; private set; } = new();
    public List<JsonObject> Subjects { get; private set; } = new();
    public List<JsonObject> Chapters { get; private set; } = new();
    public Dictionary<string, List<JsonObject>> Meta { get; private set; } = new();
    public bool IsLoading { get; private set; }
    public string? LastError { get; private set; }
    public event EventHandler? Changed;

    private void Emit() => Changed?.Invoke(this, EventArgs.Empty);

    // MARK: - Chargement

    /// Peuple le store depuis le miroir disque (offline), puis rafraîchit
    /// depuis l'API en arrière-plan — comme l'app Swift.
    public async Task LoadAllAsync()
    {
        // A mutation may finish while the initial parallel load is still
        // running. Queue the follow-up refresh instead of silently dropping it.
        await _loadGate.WaitAsync();
        IsLoading = true; LastError = null; Emit();
        try
        {
            // Hydratation miroir (rapide, synchrone)
            HydrateFromMirror();

            var tasksResp = _api.TasksAsync("list", new JsonObject
            {
                ["tables"] = new JsonArray(TableOrder.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
            });
            var subjectsResp = _api.SubjectsAsync("list", new JsonObject { ["all_chapters"] = true });
            var metaResp = _api.TasksAsync("meta");
            var settingsTask = Task.Run(async () =>
            {
                try { return await _api.CustomizationAsync(); } catch { return new JsonObject(); }
            });

            await Task.WhenAll(tasksResp, subjectsResp, metaResp);
            var t = await tasksResp; var s = await subjectsResp; var m = await metaResp;
            var settings = await settingsTask;

            var tables = new Dictionary<string, List<JsonObject>>();
            if (t["tables"] is JsonObject tObj)
                foreach (var (k, v) in tObj) tables[k] = J.Objects(v);
            Subjects = J.Objects(s["subjects"]);
            Chapters = J.Objects(s["chapters"]);
            var meta = new Dictionary<string, List<JsonObject>>();
            if (m["meta"] is JsonObject mObj)
                foreach (var (k, v) in mObj) meta[k] = J.Objects(v);

            Tables = tables; Meta = meta;
            ThemeService.Apply(settings);
            Emit();
            _ = Task.Run(PersistAndDumpAsync);
        }
        catch (Exception e)
        {
            LastError = e.Message;
        }
        finally { IsLoading = false; Emit(); _loadGate.Release(); }
    }

    private void HydrateFromMirror()
    {
        try
        {
            foreach (var table in TableOrder)
            {
                var rows = MirrorRows("timetable", table);
                if (rows.Count > 0) Tables[table] = rows;
            }
            var s = MirrorRows("subjects_data", "subjects");
            if (s.Count > 0) Subjects = s;
            var c = MirrorRows("subjects_data", "chapters");
            if (c.Count > 0) Chapters = c;
        }
        catch { }
    }

    private List<JsonObject> MirrorRows(string db, string table)
    {
        var file = Path.Combine(_mirrorDir, db, $"{table}.json");
        if (!File.Exists(file)) return new List<JsonObject>();
        return J.Objects(JsonNode.Parse(File.ReadAllText(file)));
    }

    private void MirrorSave(string db, string table, JsonNode rows)
    {
        try
        {
            var dir = Path.Combine(_mirrorDir, db);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"{table}.json"), rows.ToJsonString());
        }
        catch { }
    }

    private async Task PersistAndDumpAsync()
    {
        try
        {
            foreach (var (table, rows) in Tables)
                MirrorSave("timetable", table, new JsonArray(rows.Select(r => (JsonNode)r.DeepClone()).ToArray()));
            MirrorSave("subjects_data", "subjects", new JsonArray(Subjects.Select(r => (JsonNode)r.DeepClone()).ToArray()));
            MirrorSave("subjects_data", "chapters", new JsonArray(Chapters.Select(r => (JsonNode)r.DeepClone()).ToArray()));

            var dump = await _api.DumpAsync();
            if (dump["databases"] is JsonObject dbs)
                foreach (var (db, tablesEl) in dbs)
                    if (tablesEl is JsonObject tableMap)
                        foreach (var (table, rowsEl) in tableMap)
                            MirrorSave(db, table, rowsEl.DeepClone());
        }
        catch { }
    }

    // MARK: - Helpers lignes

    /// Toutes les lignes non-corbeille : (table, row).
    public IEnumerable<(string Table, JsonObject Row)> AllRows()
    {
        foreach (var table in TableOrder)
        {
            if (table.StartsWith("trash")) continue;
            foreach (var row in Tables.TryGetValue(table, out var rows) ? rows : new List<JsonObject>())
                yield return (table, row);
        }
    }

    public IEnumerable<(string Table, JsonObject Row)> TrashEntries()
    {
        foreach (var table in new[] { "trash_tasks", "trash_events" })
            foreach (var row in Tables.TryGetValue(table, out var rows) ? rows : new List<JsonObject>())
                yield return (table, row);
    }

    public List<JsonObject> ChaptersOf(int subjectId) =>
        Chapters.Where(c => J.Int(c, "subject_id") == subjectId).ToList();

    public string SubjectName(int id) =>
        Subjects.FirstOrDefault(s => J.Int(s, "subject_id") == id) is { } s ? J.Str(s, "subject_name") : "";

    public string ChapterName(int id) =>
        Chapters.FirstOrDefault(c => J.Int(c, "lesson_id") == id) is { } c ? J.Str(c, "lesson_name") : "";

    // MARK: - Mutations

    public async Task ToggleDoneAsync(string table, int taskId)
    {
        try
        {
            await _api.TasksAsync("toggle", new JsonObject { ["table"] = table, ["task_id"] = taskId, ["today"] = J.TodayKey() });
        }
        finally { await LoadAllAsync(); }
    }

    public async Task UpdateTaskAsync(string table, int taskId, JsonObject fields)
    {
        await _api.TasksAsync("update", new JsonObject
        { ["table"] = table, ["task_id"] = taskId, ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task DeleteTaskAsync(string table, int taskId)
    {
        try
        {
            await _api.TasksAsync("delete", new JsonObject { ["table"] = table, ["task_id"] = taskId });
        }
        finally { await LoadAllAsync(); }
    }

    public async Task RestoreTaskAsync(string table, int taskId)
    {
        try
        {
            await _api.TasksAsync("restore", new JsonObject { ["table"] = table, ["task_id"] = taskId });
        }
        finally { await LoadAllAsync(); }
    }

    public async Task CreateTaskAsync(string table, JsonObject fields)
    {
        await _api.TasksAsync("create", new JsonObject { ["table"] = table, ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task CreateSubjectAsync(JsonObject fields)
    {
        await _api.SubjectsAsync("create-subject", new JsonObject { ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task UpdateSubjectAsync(int subjectId, JsonObject fields)
    {
        await _api.SubjectsAsync("update-subject", new JsonObject
        { ["subject_id"] = subjectId, ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task DeleteSubjectAsync(int subjectId)
    {
        try
        {
            await _api.SubjectsAsync("delete-subject", new JsonObject { ["subject_id"] = subjectId });
        }
        finally { await LoadAllAsync(); }
    }

    public async Task CreateChapterAsync(JsonObject fields)
    {
        await _api.SubjectsAsync("create-chapter", new JsonObject { ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task UpdateChapterAsync(int lessonId, JsonObject fields)
    {
        await _api.SubjectsAsync("update-chapter", new JsonObject
        { ["lesson_id"] = lessonId, ["fields"] = fields.DeepClone() });
        await LoadAllAsync();
    }

    public async Task DeleteChapterAsync(int lessonId)
    {
        try
        {
            await _api.SubjectsAsync("delete-chapter", new JsonObject { ["lesson_id"] = lessonId });
        }
        finally { await LoadAllAsync(); }
    }

    // MARK: - Lookups (meta)

    public sealed record LookupOption(int Id, string Name, string Color);

    public List<LookupOption> LookupOptions(string key, string idKey, string nameKey = "name") =>
        Meta.TryGetValue(key, out var rows)
            ? rows.Select(r => new LookupOption(J.Int(r, idKey), J.Str(r, nameKey), J.Str(r, "color"))).ToList()
            : new List<LookupOption>();

    public List<LookupOption> MethodOptions() =>
        LookupOptions("methods", "method_id")
            .Select(o => o with { Name = o.Name.Length == 0 ? $"Méthode {o.Id}" : o.Name }).ToList();

    public string FolderName(string path)
    {
        if (path.Length == 0 || path == "/") return "Racine";
        var row = Meta.TryGetValue("folders", out var rows)
            ? rows.FirstOrDefault(r => J.Str(r, "path") == path) : null;
        return row != null ? J.Str(row, "name") is { Length: > 0 } n ? n : path : path;
    }
}
