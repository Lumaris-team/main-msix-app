using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Store workspace — miroir de WorkspaceStore.swift / loadAll() :
/// tables de tâches + matières/chapitres + métadonnées de lookup.
public sealed class Store
{
    public static readonly (string Key, string Label)[] TaskFieldOptions =
    {
        ("priority_id", "Priorité"), ("attention_level_id", "Attention"),
        ("subject_id", "Matière"), ("chapter_id", "Chapitre"),
        ("methods_id", "Méthode"), ("learn_method", "Méthode d’apprentissage"),
        ("flags_id", "Drapeau"), ("labels_id", "Étiquette"), ("type_id", "Type"),
        ("path", "Dossier"), ("text_body", "Détails"), ("comments", "Commentaires"),
        ("linked_action", "Action liée"), ("remind_date", "Échéance"),
        ("reminder", "Rappel"), ("push_tasks", "Notifications"), ("duration", "Durée estimée"),
        ("steps", "Étapes"), ("urls", "Liens"), ("attachements_id", "Pièces jointes"),
        ("is_homework", "Marqueur devoir"), ("after_class", "Après le cours"),
        ("allow_luma_to_do_it", "Action réalisable par Luma"),
        ("scope", "Domaine"), ("daypart", "Moment de la journée"), ("chapter_part_id", "Partie du chapitre"),
        ("ai_comments", "Commentaire IA"), ("homeworks_id", "Devoir ÉcoleDirecte"), ("ed_blocks", "Interactions ÉcoleDirecte"),
        ("frequency", "Récurrence"), ("periods", "Périodes incluses"), ("excludes_periods", "Périodes exclues"),
    };
    public static readonly (string Key, string Label)[] LearnMethodOptions =
    {
        ("feynman", "Apprendre un cours — Méthode Feynman"),
        ("guided", "Apprendre un cours — Apprentissage guidé"),
        ("chunking", "Apprendre un cours — Segmentation"),
        ("examples", "Apprendre un cours — Par les exemples"),
        ("analogies", "Apprendre un cours — Par les analogies"),
        ("socratic", "Apprendre un cours — Questionnement socratique"),
        ("dual_coding", "Apprendre un cours — Dual coding"),
        ("active_recall", "Apprendre un cours — Rappel actif"),
        ("spaced", "Réviser un cours — Répétition espacée"),
        ("targeted", "Réviser un cours — Révision ciblée"),
        ("cumulative", "Réviser un cours — Révision cumulative"),
        ("interleaving", "Réviser un cours — Révision intercalée"),
        ("leitner", "Réviser un cours — Leitner"),
        ("smart_plan", "Réviser un cours — Plan de révision intelligent"),
        ("skim", "Relecture rapide — Skimming"),
        ("scan", "Relecture rapide — Scanning"),
        ("keywords", "Relecture rapide — Mots-clés"),
        ("outline_read", "Relecture rapide — Titres et sous-titres"),
        ("synth_read", "Relecture rapide — Lecture synthétique"),
        ("reactivation", "Relecture rapide — Réactivation"),
        ("quick_check", "Tester ses connaissances — Mini-test"),
        ("open_questions", "Tester ses connaissances — Questions ouvertes"),
        ("true_false", "Tester ses connaissances — Vrai ou faux"),
        ("fill_blanks", "Tester ses connaissances — Texte à trous"),
        ("reverse_questions", "Tester ses connaissances — Questions inversées"),
        ("restatement", "Tester ses connaissances — Test de restitution"),
        ("diagnose", "Tester ses connaissances — Test diagnostique"),
        ("activities", "Tester ses connaissances — QCM / examen blanc"),
        ("course_outline", "Structurer le cours — Plan hiérarchique"),
        ("mindmap", "Structurer le cours — Carte mentale"),
        ("concept_map", "Structurer le cours — Concept map"),
        ("table", "Structurer le cours — Tableau comparatif"),
        ("timeline", "Structurer le cours — Frise chronologique"),
        ("logic_tree", "Structurer le cours — Arbre logique"),
        ("glossary", "Structurer le cours — Glossaire"),
        ("priorities", "Structurer le cours — Hiérarchisation"),
        ("exercises", "Approfondir en s’exerçant — Exercices progressifs"),
        ("direct_application", "Approfondir en s’exerçant — Application directe"),
        ("problems", "Approfondir en s’exerçant — Résolution de problèmes"),
        ("transfer", "Approfondir en s’exerçant — Transfert"),
        ("pbl", "Approfondir en s’exerçant — Apprentissage par problèmes"),
        ("learning_from_errors", "Approfondir en s’exerçant — Apprentissage par erreurs"),
        ("synthesis_exercises", "Approfondir en s’exerçant — Exercices de synthèse"),
        ("case_study", "Approfondir en s’exerçant — Cas pratiques"),
        ("oral", "Approfondir en s’exerçant — Interrogation orale"),
        ("summary", "Fiches de révision — Fiche synthétique"),
        ("fiches", "Fiches de révision — Fiches recto-verso"),
        ("fiche_theme", "Fiches de révision — Fiches thématiques"),
        ("fiche_definitions", "Fiches de révision — Fiche définitions"),
        ("fiche_formulas", "Fiches de révision — Fiche formules"),
        ("fiche_method", "Fiches de révision — Fiche méthode"),
        ("fiche_errors", "Fiches de révision — Fiche erreurs"),
        ("fiche_chrono", "Fiches de révision — Fiche chronologique"),
        ("flashcards", "Flashcards — Flashcards"),
        ("immediate_recall", "Revoir le cours du jour — Rappel actif immédiat"),
        ("blurting", "Revoir le cours du jour — Blurting"),
        ("mini_test", "Revoir le cours du jour — Mini-test de compréhension"),
        ("today_fiche", "Revoir le cours du jour — Fiche automatique du jour"),
        ("prerequisites", "Revoir le cours du jour — Révision des prérequis"),
        ("error_journal", "Fonctionnalités intelligentes — Journal des erreurs"),
        ("weekly_errors", "Fonctionnalités intelligentes — Erreurs de la semaine"),
        ("error_analysis", "Fonctionnalités intelligentes — Analyse des erreurs"),
        ("gap_prediction", "Fonctionnalités intelligentes — Prédiction des lacunes"),
        ("global_synthesis", "Révision globale — Révision globale"),
    };
    public const string TaskFieldsSetting = "tasks.field_visibility";
    public static readonly string[] TableOrder =
        { "tasks", "repeat_tasks", "events", "repeat_events", "trash_tasks", "trash_events" };
    public static readonly (string Key, string Label)[] LinkedActionOptions =
    {
        ("", "—"), ("import", "Importer une leçon"), ("course", "Générer le cours"),
        ("flashcards", "Flashcards"), ("activities", "Activités / tests"), ("review", "Révision"),
        ("examplan", "Planifier le contrôle"), ("ask", "Poser une question IA"),
        ("edit", "Modifier le cours"), ("eval", "Évaluation"),
        ("course-view", "Consulter le cours"), ("graph", "Laboratoire de graphiques"),
        ("translator", "Traducteur de cours"), ("quiz", "Lancer un quiz"), ("lumaquiz", "Quiz Luma"),
        ("learn", "Apprentissage guidé"), ("run", "Lancer un test"),
        ("session-dashboard", "Tableau de bord d’apprentissage"),
        ("session-exercise", "Séance d’exercices"), ("session-review", "Séance de révision des flashcards"),
        ("flashcards-review", "Révision libre des flashcards"), ("editai", "Modifier le cours avec l’IA"),
        ("evaluations", "Voir les évaluations"), ("mindmap", "Carte mentale"), ("diagram", "Schéma"),
        ("translations", "Traductions"), ("definitions", "Définitions"), ("export", "Exporter le chapitre"),
        ("visuals-refresh", "Régénérer les visuels"),
    };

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
    public Dictionary<string, bool> TaskFieldVisibility { get; private set; } = TaskFieldOptions.ToDictionary(x => x.Key, _ => true);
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
            var workspacePrefsTask = Task.Run(async () =>
            {
                try { return await _api.WorkspacePrefsAsync(); } catch { return new JsonObject(); }
            });

            await Task.WhenAll(tasksResp, subjectsResp, metaResp);
            var t = await tasksResp; var s = await subjectsResp; var m = await metaResp;
            var settings = await settingsTask;
            var workspacePrefs = await workspacePrefsTask;

            var tables = new Dictionary<string, List<JsonObject>>();
            if (t["tables"] is JsonObject tObj)
                foreach (var (k, v) in tObj) tables[k] = J.Objects(v);
            Subjects = J.Objects(s["subjects"]);
            Chapters = J.Objects(s["chapters"]);
            var meta = new Dictionary<string, List<JsonObject>>();
            if (m["meta"] is JsonObject mObj)
                foreach (var (k, v) in mObj) meta[k] = J.Objects(v);

            Tables = tables; Meta = meta;
            if (workspacePrefs[TaskFieldsSetting] is JsonObject entry && entry["value"] is JsonObject visibility)
            {
                TaskFieldVisibility = TaskFieldOptions.ToDictionary(x => x.Key, x =>
                {
                    try { return visibility[x.Key]?.GetValue<bool>() ?? true; } catch { return true; }
                });
            }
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

    public bool TaskFieldIsVisible(string key) => !TaskFieldVisibility.TryGetValue(key, out var visible) || visible;

    public void ApplyTaskFieldVisibility(JsonObject value)
    {
        TaskFieldVisibility = TaskFieldOptions.ToDictionary(x => x.Key, x =>
        {
            try { return value[x.Key]?.GetValue<bool>() ?? true; } catch { return true; }
        });
        Emit();
    }

    public async Task SetTaskFieldVisibilityAsync(string key, bool visible)
    {
        if (TaskFieldOptions.All(x => x.Key != key)) return;
        TaskFieldVisibility[key] = visible;
        var value = new JsonObject();
        foreach (var (field, _) in TaskFieldOptions) value[field] = TaskFieldIsVisible(field);
        await _api.SaveWorkspacePrefAsync(TaskFieldsSetting, value);
        Emit();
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
