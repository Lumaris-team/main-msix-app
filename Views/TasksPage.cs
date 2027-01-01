using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Tâches — miroir de TasksView.swift : filtres Aujourd'hui/Toutes/Corbeille,
/// recherche + ajout, groupement (Échéance/Matière/Priorité/Étiquette/Type/
/// Dossier/Aucun) et tri (Date/Priorité/Titre/Récent), persistés.
public sealed class TasksPage : LumarisPage
{
    /// Deep-links : lumaris://tasks?new=1 / ?filter=0 (raccourcis Windows).
    public static bool PendingNewTask;
    public static int PendingFilter = 1;

    private static readonly string[] Filters = { "Aujourd'hui", "Toutes", "Corbeille" };
    private static readonly (string Key, string Label)[] GroupOptions =
    {
        ("due", "Échéance"), ("subject", "Matière"), ("priority", "Priorité"),
        ("label", "Étiquette"), ("type", "Type"), ("path", "Dossier"), ("none", "Aucun"),
    };
    private static readonly (string Key, string Label)[] SortOptions =
        { ("date", "Date"), ("priority", "Priorité"), ("title", "Titre"), ("recent", "Récent") };

    private int _filter = PendingFilter;
    private string _query = "";
    private string _groupBy = "due";
    private string _sortBy = "date";
    private int _sortDir = 1;

    private readonly StackPanel _root;
    private readonly ItemsRepeater _list;
    private readonly TextBox _search;
    private readonly StackPanel _taskControls;
    private readonly InfoBar _error;
    private readonly ScrollViewer _scroll;

    public TasksPage()
    {
        PendingNewTask = false; PendingFilter = 1;
        LoadPrefs();

        _root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _root };
        Content = _scroll;

        var header = new Grid { ColumnSpacing = 10 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _search = new TextBox { PlaceholderText = "Rechercher…", Width = 340 };
        _search.TextChanged += (_, _) => { _query = _search.Text; Rebuild(); };
        var addBtn = new Button { Content = "+", FontSize = 20, Width = 44, Height = 44, CornerRadius = new CornerRadius(22), VerticalAlignment = VerticalAlignment.Center };
        addBtn.Click += async (_, _) => await OpenEditorAsync(null, "tasks");
        searchRow.Children.Add(_search); searchRow.Children.Add(addBtn);
        Grid.SetColumn(searchRow, 0); header.Children.Add(searchRow);

        // Group / sort controls
        _taskControls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        BuildTaskControls();
        Grid.SetColumn(_taskControls, 1); header.Children.Add(_taskControls);
        _root.Children.Add(header);

        // Filtres
        var filterPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _root.Children.Add(filterPanel);

        _error = UiKit.ErrorBar(null);
        _root.Children.Add(_error);

        _list = new ItemsRepeater { Layout = new StackLayout { Orientation = Orientation.Vertical, Spacing = 8 } };
        _list.ItemTemplate = new FuncDataTemplate<TaskItem>((item, _) => TaskCard(item));
        _root.Children.Add(_list);

        Store.Changed += (_, _) => DispatcherQueue.TryEnqueue(Rebuild);
        BuildFilters(filterPanel);
        Rebuild();
    }

    private void LoadPrefs()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumaris");
            var f = Path.Combine(dir, "prefs.json");
            if (!File.Exists(f)) return;
            var n = JsonNode.Parse(File.ReadAllText(f)) as JsonObject;
            if (n == null) return;
            _groupBy = J.Str(n, "taskGroupBy") is { Length: > 0 } g ? g : "due";
            _sortBy = J.Str(n, "taskSortBy") is { Length: > 0 } s ? s : "date";
            if (n["taskSortDir"] is JsonValue v && v.TryGetValue<int>(out var d)) _sortDir = d;
        }
        catch { }
    }

    private void SavePrefs()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumaris");
            Directory.CreateDirectory(dir);
            var f = Path.Combine(dir, "prefs.json");
            var n = File.Exists(f) ? JsonNode.Parse(File.ReadAllText(f)) as JsonObject ?? new JsonObject() : new JsonObject();
            n["taskGroupBy"] = _groupBy; n["taskSortBy"] = _sortBy; n["taskSortDir"] = _sortDir;
            File.WriteAllText(f, n.ToJsonString());
        }
        catch { }
    }

    private void BuildFilters(StackPanel panel)
    {
        panel.Children.Clear();
        var picker = UiKit.PillPicker(Filters, _filter, i => { _filter = i; Rebuild(); });
        panel.Children.Add(picker);
    }

    private ComboBox MakeCombo((string Key, string Label)[] options, string current, Action<string> onSelect)
    {
        var cb = new ComboBox { Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (key, label) in options)
        {
            var item = new ComboBoxItem { Content = label, Tag = key };
            if (key == current) cb.SelectedItem = item;
            cb.Items.Add(item);
        }
        cb.SelectionChanged += (_, _) =>
        {
            if (cb.SelectedItem is ComboBoxItem { Tag: string k }) onSelect(k);
        };
        return cb;
    }

    private UIElement MakeSortCombo((string Key, string Label)[] options)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        sp.Children.Add(MakeCombo(options, _sortBy, v =>
        {
            _sortBy = v;
            _sortDir = v is "priority" or "recent" ? -1 : 1;
            SavePrefs(); Rebuild();
        }));
        var flip = new Button { Content = _sortDir == 1 ? "↑" : "↓", Padding = new Thickness(10, 5, 10, 5), FontSize = 13 };
        flip.Click += (_, _) => { _sortDir = -_sortDir; flip.Content = _sortDir == 1 ? "↑" : "↓"; SavePrefs(); Rebuild(); };
        sp.Children.Add(flip);
        return sp;
    }

    private void BuildTaskControls()
    {
        var groups = GroupOptions.Where(option => GroupField(option.Key) is not string field || Store.TaskFieldIsVisible(field)).ToArray();
        if (groups.All(option => option.Key != _groupBy)) _groupBy = "none";
        var sorts = SortOptions.Where(option => option.Key switch
        {
            "priority" => Store.TaskFieldIsVisible("priority_id"),
            "date" => Store.TaskFieldIsVisible("remind_date"),
            _ => true,
        }).ToArray();
        if (sorts.All(option => option.Key != _sortBy)) _sortBy = "title";
        _taskControls.Children.Clear();
        _taskControls.Children.Add(MakeCombo(groups, _groupBy, v => { _groupBy = v; SavePrefs(); Rebuild(); }));
        _taskControls.Children.Add(MakeSortCombo(sorts));
    }

    // ----- Données -----

    private record TaskItem(string Header, string? Color, List<(string Table, JsonObject Row)> Rows, bool IsHeader);

    private IEnumerable<(string Table, JsonObject Row)> Entries()
    {
        if (_filter == 2)
        {
            foreach (var (table, row) in Store.TrashEntries())
                if (Matches(row)) yield return (table, row);
        }
        else
        {
            foreach (var (table, row) in Store.AllRows())
            {
                if (_filter == 0 && !IsToday(table, row)) continue;
                if (Matches(row)) yield return (table, row);
            }
        }
    }

    private bool Matches(JsonObject row)
    {
        if (_query.Length == 0) return true;
        var q = _query.ToLowerInvariant();
        return J.Str(row, "title").ToLowerInvariant().Contains(q) ||
               (Store.TaskFieldIsVisible("text_body") && J.Str(row, "text_body").ToLowerInvariant().Contains(q));
    }

    private static bool IsToday(string table, JsonObject row)
    {
        var d = J.RowDate(row, table);
        return d.HasValue && d.Value.Date == DateTime.Today;
    }

    private (string Title, string Color) Lookup(string key, string idKey, int id, string fallback)
    {
        if (id <= 0) return ("", "");
        var o = Store.LookupOptions(key, idKey).FirstOrDefault(x => x.Id == id);
        return o == null ? (fallback, "") : (o.Name.Length == 0 ? fallback : o.Name, o.Color);
    }

    private string FolderName(JsonObject row)
    {
        var p = J.Str(row, "path");
        return Store.FolderName(p.Length == 0 ? "/" : p);
    }

    private string DueBucket((string Table, JsonObject Row) e)
    {
        if (J.RowDone(e.Row, e.Table)) return "done";
        var d = J.RowDate(e.Row, e.Table);
        if (!d.HasValue) return "nodate";
        var t = DateTime.Today;
        var tomorrow = t.AddDays(1); var week = t.AddDays(7);
        if (d.Value < t) return "overdue";
        if (d.Value < tomorrow) return "today";
        if (d.Value < week) return "week";
        return "later";
    }

    private static readonly string[] DueOrder = { "overdue", "today", "week", "later", "nodate", "done" };
    private static readonly Dictionary<string, string> DueTitles = new()
    {
        ["overdue"] = "En retard", ["today"] = "Aujourd'hui", ["week"] = "Cette semaine",
        ["later"] = "Plus tard", ["nodate"] = "Sans date", ["done"] = "Terminées",
    };

    private int Compare((string Table, JsonObject Row) a, (string Table, JsonObject Row) b)
    {
        var ra = a.Row; var rb = b.Row;
        int c;
        if (_sortBy == "date")
        {
            var da = J.RowDate(ra, a.Table); var db = J.RowDate(rb, b.Table);
            if (da == null && db == null) c = 0;
            else if (da == null) return 1 * _sortDir; // sans date toujours à la fin
            else if (db == null) return -1 * _sortDir;
            else c = DateTime.Compare(da.Value, db.Value);
        }
        else
        {
            c = _sortBy switch
            {
                "priority" => J.Int(ra, "priority_id") - J.Int(rb, "priority_id"),
                "title" => string.Compare(J.Str(ra, "title"), J.Str(rb, "title"), StringComparison.OrdinalIgnoreCase),
                "recent" => J.Int(ra, "task_id") - J.Int(rb, "task_id"),
                _ => 0,
            };
        }
        if (c == 0) c = J.Int(ra, "task_id") - J.Int(rb, "task_id");
        return c * _sortDir;
    }

    private List<TaskItem> BuildGroups()
    {
        var entries = Entries().ToList();
        var result = new List<TaskItem>();
        if (entries.Count == 0) return result;

        List<(string Table, JsonObject Row)> Sorted(List<(string Table, JsonObject Row)> l) =>
            l.OrderBy(x => x, Comparer<(string Table, JsonObject Row)>.Create((a, b) => Compare(a, b))).ToList();

        if (_groupBy == "none")
        {
            result.Add(new TaskItem("", null, Sorted(entries), true));
            return result;
        }

        if (_groupBy is "subject" or "priority" or "label" or "type" or "path")
        {
            var buckets = new Dictionary<string, (string Title, string Color, List<(string, JsonObject)> Rows)>();
            foreach (var e in entries)
            {
                var (key, title, color) = AttrGroup(e);
                if (!buckets.ContainsKey(key)) buckets[key] = (title, color, new());
                buckets[key].Rows.Add((e.Table, e.Row));
            }
            foreach (var kv in buckets.OrderBy(kv =>
                (kv.Value.Title.StartsWith("Sans") || kv.Value.Title == "Racine") ? 1 : 0)
                .ThenBy(kv => kv.Value.Title, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(new TaskItem(kv.Value.Title, kv.Value.Color.Length > 0 ? kv.Value.Color : null,
                    Sorted(kv.Value.Rows), true));
            }
            return result;
        }

        if (_filter == 1) // « Toutes » + échéance → sections par jour
        {
            var byDay = new SortedDictionary<DateTime, List<(string, JsonObject)>>();
            var undated = new List<(string, JsonObject)>();
            foreach (var e in entries)
            {
                var d = J.RowDate(e.Row, e.Table);
                if (d.HasValue)
                {
                    var day = d.Value.Date;
                    if (!byDay.ContainsKey(day)) byDay[day] = new();
                    byDay[day].Add(e);
                }
                else undated.Add(e);
            }
            foreach (var (day, rows) in byDay)
                result.Add(new TaskItem(J.FmtDayTitle(day), null, Sorted(rows), true));
            if (undated.Count > 0) result.Add(new TaskItem("Sans date", null, Sorted(undated), true));
            return result;
        }

        // Échéance hors « Toutes » → buckets retard/aujourd'hui/…
        var dueBuckets = new Dictionary<string, List<(string, JsonObject)>>();
        foreach (var e in entries)
        {
            var k = DueBucket(e);
            if (!dueBuckets.ContainsKey(k)) dueBuckets[k] = new();
            dueBuckets[k].Add(e);
        }
        foreach (var k in DueOrder)
            if (dueBuckets.TryGetValue(k, out var rows))
                result.Add(new TaskItem(DueTitles[k], null, Sorted(rows), true));
        return result;
    }

    private static string? GroupField(string key) => key switch
    {
        "due" => "remind_date", "subject" => "subject_id", "priority" => "priority_id", "label" => "labels_id",
        "type" => "type_id", "path" => "path", _ => null,
    };

    private (string Key, string Title, string Color) AttrGroup((string Table, JsonObject Row) e)
    {
        var row = e.Row;
        switch (_groupBy)
        {
            case "subject":
                var sid = J.Int(row, "subject_id");
                return ($"s{sid}", sid > 0 ? Store.SubjectName(sid) : "Sans matière", "");
            case "priority":
                var pid = J.Int(row, "priority_id");
                var (pn, pc) = Lookup("priorities", "priority_id", pid, "");
                return ($"p{pid}", pn.Length > 0 ? pn : pid > 0 ? $"Priorité {pid}" : "Sans priorité", pc);
            case "label":
                var lid = J.Int(row, "labels_id");
                var (ln, lc) = Lookup("labels", "label_id", lid, "");
                return ($"l{lid}", ln.Length > 0 ? ln : lid > 0 ? $"Étiquette {lid}" : "Sans étiquette", lc);
            case "type":
                var tid = J.Int(row, "type_id");
                var (tn, tc) = Lookup("types", "type_id", tid, "");
                return ($"t{tid}", tn.Length > 0 ? tn : tid > 0 ? $"Type {tid}" : "Sans type", tc);
            case "path":
                var p = J.Str(row, "path");
                return ($"d{p}", FolderName(row), "");
            default:
                return ("", "", "");
        }
    }

    private void Rebuild()
    {
        BuildTaskControls();
        var groups = BuildGroups();
        // Aplatit headers + lignes dans une seule liste pour l'ItemsRepeater
        var flat = new List<TaskItem>();
        foreach (var g in groups)
        {
            flat.Add(g);
            foreach (var r in g.Rows)
                flat.Add(new TaskItem("", null, new List<(string, JsonObject)> { r }, false));
        }
        _list.ItemsSource = flat.Count > 0 ? flat
            : new List<TaskItem> { new TaskItem("Rien ici", null, new(), true) };
    }

    private UIElement TaskCard(TaskItem item)
    {
        if (item.IsHeader)
        {
            if (item.Rows.Count == 0 && item.Header == "Rien ici")
                return UiKit.EmptyState("Rien ici", _query.Length == 0 ? "Aucune tâche dans cette vue." : $"Aucun résultat pour « {_query} ».");
            return UiKit.GroupHeader(item.Header, item.Rows.Count, item.Color);
        }
        var (table, row) = item.Rows[0];
        var done = J.RowDone(row, table);
        var isTrash = table.StartsWith("trash");
        var d = J.RowDate(row, table);

        var card = UiKit.Card(12);
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Checkbox fait / à faire
        var check = new ToggleButton
        {
            IsChecked = done, IsEnabled = !isTrash,
            Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Top,
            FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 16,
            Content = done ? "\uE73E" : "\uE73F", // check / circle
        };
        check.Click += async (_, _) =>
            await RunAsync(() => Store.ToggleDoneAsync(table, J.Int(row, "task_id")), m => _error.Message = m);
        Grid.SetColumn(check, 0); grid.Children.Add(check);

        var body = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(new TextBlock
        {
            Text = J.Str(row, "title") is { Length: > 0 } t ? t : "Sans titre",
            FontWeight = Microsoft.UI.Text.FontWeights.Medium, FontSize = 14,
            Foreground = done ? UiKit.SecondaryText : UiKit.PrimaryText,
            TextDecorations = done ? TextDecorations.Strikethrough : null,
            TextWrapping = TextWrapping.Wrap,
        });
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (Store.TaskFieldIsVisible("remind_date") && d.HasValue)
        {
            var overdue = d.Value < DateTime.Today && !done;
            meta.Children.Add(new TextBlock
            {
                Text = J.FmtDate(d), FontSize = 12,
                Foreground = new SolidColorBrush(overdue ? Microsoft.UI.Color.FromArgb(255, 0xEF, 0x53, 0x50) : Microsoft.UI.Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            });
        }
        if (Store.TaskFieldIsVisible("chapter_id") && J.Int(row, "chapter_id") > 0)
        {
            var chip = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2),
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0x00, 0xD4, 0xFF)),
                Child = new TextBlock { Text = Store.ChapterName(J.Int(row, "chapter_id")), FontSize = 10, Foreground = UiKit.Accent },
            };
            meta.Children.Add(chip);
        }
        if (Store.TaskFieldIsVisible("frequency") && J.Str(row, "frequency").Length > 0)
            meta.Children.Add(new FontIcon { Glyph = "\uE8D1", FontSize = 12, Foreground = UiKit.SecondaryText });
        var dur = J.FmtDuration(J.Int(row, "duration"));
        if (Store.TaskFieldIsVisible("duration") && dur.Length > 0)
            meta.Children.Add(new TextBlock { Text = dur, FontSize = 11, Foreground = UiKit.Accent, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(meta);
        Grid.SetColumn(body, 1); grid.Children.Add(body);

        // Action corbeille / restaurer
        var action = new Button
        {
            FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 14,
            Width = 36, Height = 36, Padding = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(isTrash ? Microsoft.UI.Color.FromArgb(255, 0x42, 0xA5, 0xF5) : Microsoft.UI.Color.FromArgb(255, 0xFF, 0xA7, 0x26)),
            Content = isTrash ? "\uE777" : "\uE74D", // undo / delete
            VerticalAlignment = VerticalAlignment.Center,
        };
        action.Click += async (_, _) =>
        {
            if (isTrash)
                await RunAsync(() => Store.RestoreTaskAsync(table, J.Int(row, "task_id")), m => _error.Message = m);
            else
                await RunAsync(() => Store.DeleteTaskAsync(table, J.Int(row, "task_id")), m => _error.Message = m);
        };
        Grid.SetColumn(action, 2); grid.Children.Add(action);

        UiKit.SetCardContent(card, grid);
        card.PointerPressed += async (_, _) => await OpenDetailAsync(table, row);
        return card;
    }

    // ----- Détail / édition -----

    private async Task OpenDetailAsync(string table, JsonObject row)
    {
        var entry = (table, row);
        ContentDialog? dlg = null;
        var content = BuildDetailContent(entry, onEdit: () =>
        {
            dlg?.Hide();
            _ = OpenEditorAsync(row, table);
        }, onDelete: async () =>
        {
            dlg?.Hide();
            await RunAsync(() => Store.DeleteTaskAsync(table, J.Int(row, "task_id")), m => _error.Message = m);
        });
        dlg = new ContentDialog
        {
            Title = "Tâche",
            PrimaryButtonText = "Fermer",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
            Content = content,
        };
        await dlg.ShowAsync();
    }

    private UIElement BuildDetailContent((string Table, JsonObject Row) e, Action onEdit, Func<Task> onDelete)
    {
        var (table, row) = e;
        var sp = new StackPanel { Spacing = 12, MinWidth = 420 };
        var card = UiKit.Card(16);
        var inner = new StackPanel { Spacing = 8 };
        inner.Children.Add(new TextBlock { Text = J.Str(row, "title") is { Length: > 0 } t ? t : "Sans titre", FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        inner.Children.Add(new TextBlock { Text = J.RowDone(row, table) ? "Fait" : "À faire", FontSize = 12, Foreground = UiKit.SecondaryText });
        UiKit.SetCardContent(card, inner);
        sp.Children.Add(card);

        void Field(string label, string value)
        {
            if (value.Length == 0) return;
            var rowPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            rowPanel.Children.Add(new TextBlock { Text = label, Width = 110, Foreground = UiKit.SecondaryText, FontSize = 13 });
            rowPanel.Children.Add(new TextBlock { Text = value, Foreground = UiKit.PrimaryText, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(rowPanel);
        }

        if (Store.TaskFieldIsVisible("remind_date")) Field("Échéance", J.FmtDateTime(J.RowDate(row, table)));
        var durEst = J.FmtDuration(J.Int(row, "duration"));
        if (Store.TaskFieldIsVisible("duration") && durEst.Length > 0) Field("Durée estimée", durEst);
        if (Store.TaskFieldIsVisible("frequency") && J.Str(row, "frequency").Length > 0)
            Field("Fréquence", J.Str(row, "frequency") switch
            {
                "daily" => "Quotidien", "weekly" => "Hebdomadaire", "monthly" => "Mensuel",
                "yearly" => "Annuel", "custom" => "Personnalisé", var f => f,
            });
        if (Store.TaskFieldIsVisible("subject_id") && J.Int(row, "subject_id") > 0) Field("Matière", Store.SubjectName(J.Int(row, "subject_id")));
        if (Store.TaskFieldIsVisible("chapter_id") && J.Int(row, "chapter_id") > 0) Field("Chapitre", Store.ChapterName(J.Int(row, "chapter_id")));
        if (Store.TaskFieldIsVisible("methods_id") && J.Int(row, "methods_id") > 0)
        {
            var option = Store.MethodOptions().FirstOrDefault(o => o.Id == J.Int(row, "methods_id"));
            if (option is not null) Field("Méthode", option.Name);
        }
        if (Store.TaskFieldIsVisible("learn_method") && J.Str(row, "learn_method").Length > 0)
        {
            var key = J.Str(row, "learn_method");
            Field("Méthode d’apprentissage", Lumaris.Services.Store.LearnMethodOptions
                .FirstOrDefault(o => o.Key == key).Label ?? key);
        }
        if (Store.TaskFieldIsVisible("linked_action") && J.Str(row, "linked_action").Length > 0)
        {
            var action = J.Str(row, "linked_action");
            Field("Action", Lumaris.Services.Store.LinkedActionOptions
                .FirstOrDefault(o => o.Key == action).Label ?? action);
        }
        if (Store.TaskFieldIsVisible("text_body") && J.Str(row, "text_body").Length > 0) Field("Détails", J.Str(row, "text_body"));
        if (Store.TaskFieldIsVisible("comments") && J.Str(row, "comments").Length > 0) Field("Commentaires", J.Str(row, "comments"));

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        var edit = new Button { Content = "Modifier" };
        edit.Click += (_, _) => onEdit();
        var del = new Button { Content = "Corbeille", Foreground = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xEF, 0x53, 0x50)) };
        del.Click += async (_, _) => await onDelete();
        btnRow.Children.Add(edit); btnRow.Children.Add(del);
        sp.Children.Add(btnRow);
        return new ScrollViewer { Content = sp, MaxHeight = 560 };
    }

    internal async Task OpenEditorAsync(JsonObject? row, string table)
    {
        var editor = new TaskEditorDialog(Store, table, row);
        await editor.ShowAsync();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (PendingNewTask)
        {
            PendingNewTask = false;
            _ = OpenEditorAsync(null, "tasks");
        }
    }
}
