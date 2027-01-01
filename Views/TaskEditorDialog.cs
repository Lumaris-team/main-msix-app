using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Éditeur de tâche — miroir de TaskEditorView.swift : tous les champs
/// (dates, fréquence, matter/chapitre/méthode/priorité/attention/drapeau/
/// étiquette, action liée) envoyés via api.tasks create/update.
public sealed class TaskEditorDialog : ContentDialog
{
    private readonly Store _store;
    private readonly string _table;
    private readonly JsonObject? _row;

    private readonly TextBox _title = new() { Header = "Titre" };
    private readonly TextBox _body = new() { Header = "Détails", AcceptsReturn = true, Height = 80, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _comments = new() { Header = "Commentaires", AcceptsReturn = true, Height = 70, TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _isDone = new() { Content = "Terminée" };
    private readonly CheckBox _isHomework = new() { Content = "Devoir" };
    private readonly CheckBox _allowLumaToDoIt = new() { Content = "Luma peut s’en charger" };
    private readonly CheckBox _pushTasks = new() { Content = "Notifications push" };
    private readonly CheckBox _hasDate = new() { Content = "Date d'échéance" };
    private readonly DatePicker _datePicker = new() { Visibility = Visibility.Collapsed };
    private readonly ComboBox _entityType = new() { Header = "Type", Width = 260 };
    private readonly StackPanel _recurrenceExtras = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly List<(DatePicker Start, DatePicker End)> _includedRanges = new();
    private readonly List<(DatePicker Start, DatePicker End)> _excludedRanges = new();
    private FrameworkElement? _lumaCard;
    private readonly CheckBox _remind = new() { Content = "Rappel actif" };
    private readonly ComboBox _frequency = new() { Header = "Fréquence", Width = 200 };
    private readonly NumberBox _durHours = new() { Header = "Heures", Width = 110, Minimum = 0, Maximum = 99, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
    private readonly NumberBox _durMinutes = new() { Header = "Minutes", Width = 110, Minimum = 0, Maximum = 59, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
    private readonly ComboBox _subject = new() { Header = "Matière", Width = 240 };
    private readonly ComboBox _chapter = new() { Header = "Chapitre", Width = 240 };
    private readonly ComboBox _method = new() { Header = "Méthode", Width = 240 };
    private readonly ComboBox _priority = new() { Header = "Priorité", Width = 240 };
    private readonly ComboBox _attention = new() { Header = "Attention", Width = 240 };
    private readonly ComboBox _flag = new() { Header = "Drapeau", Width = 240 };
    private readonly ComboBox _label = new() { Header = "Étiquette", Width = 240 };
    private readonly ComboBox _action = new() { Header = "Action liée", Width = 240 };
    private readonly ComboBox _learnMethod = new() { Header = "Méthode d’apprentissage", Width = 360 };
    private readonly InfoBar _error = new() { Severity = InfoBarSeverity.Error, IsOpen = false, IsClosable = true };
    private string _entityTypeKey = "tasks";

    private static readonly (string Key, string Label)[] Freqs =
    {
        ("", "Aucune"), ("daily", "Quotidien"), ("weekly", "Hebdomadaire"),
        ("monthly", "Mensuel"), ("yearly", "Annuel"), ("custom", "Personnalisé"),
    };
    public TaskEditorDialog(Store store, string table, JsonObject? row)
    {
        _store = store; _table = table; _row = row;
        var isNew = row == null;
        var taskTable = isNew
            ? (table is "events" or "repeat_events" ? table : "tasks")
            : table;
        _entityTypeKey = taskTable;

        bool FieldVisible(string key) => store.TaskFieldIsVisible(key);
        _body.Visibility = FieldVisible("text_body") ? Visibility.Visible : Visibility.Collapsed;
        _comments.Visibility = FieldVisible("comments") ? Visibility.Visible : Visibility.Collapsed;
        _isHomework.Visibility = FieldVisible("is_homework") ? Visibility.Visible : Visibility.Collapsed;
        _allowLumaToDoIt.Visibility = FieldVisible("allow_luma_to_do_it") && (taskTable is "tasks" or "repeat_tasks") ? Visibility.Visible : Visibility.Collapsed;
        _pushTasks.Visibility = FieldVisible("push_tasks") ? Visibility.Visible : Visibility.Collapsed;
        _hasDate.Visibility = FieldVisible("remind_date") ? Visibility.Visible : Visibility.Collapsed;
        _remind.Visibility = FieldVisible("reminder") ? Visibility.Visible : Visibility.Collapsed;
        _durHours.Visibility = FieldVisible("duration") ? Visibility.Visible : Visibility.Collapsed;
        _durMinutes.Visibility = FieldVisible("duration") ? Visibility.Visible : Visibility.Collapsed;
        _subject.Visibility = FieldVisible("subject_id") ? Visibility.Visible : Visibility.Collapsed;
        _chapter.Visibility = FieldVisible("chapter_id") ? Visibility.Visible : Visibility.Collapsed;
        _method.Visibility = FieldVisible("methods_id") ? Visibility.Visible : Visibility.Collapsed;
        _priority.Visibility = FieldVisible("priority_id") ? Visibility.Visible : Visibility.Collapsed;
        _attention.Visibility = FieldVisible("attention_level_id") ? Visibility.Visible : Visibility.Collapsed;
        _flag.Visibility = FieldVisible("flags_id") ? Visibility.Visible : Visibility.Collapsed;
        _label.Visibility = FieldVisible("labels_id") ? Visibility.Visible : Visibility.Collapsed;
        _action.Visibility = FieldVisible("linked_action") ? Visibility.Visible : Visibility.Collapsed;
        _learnMethod.Visibility = FieldVisible("learn_method") ? Visibility.Visible : Visibility.Collapsed;

        Title = isNew ? "Nouvelle tâche" : "Modifier";
        PrimaryButtonText = "Enregistrer";
        CloseButtonText = "Annuler";
        DefaultButton = ContentDialogButton.Primary;

        // Lookup helpers
        void FillCombo(ComboBox cb, IEnumerable<(int Id, string Name)> options, int current)
        {
            cb.Items.Add(new ComboBoxItem { Content = "—", Tag = 0 });
            foreach (var (id, name) in options)
                cb.Items.Add(new ComboBoxItem { Content = name, Tag = id });
            for (var i = 0; i < cb.Items.Count; i++)
                if (cb.Items[i] is ComboBoxItem { Tag: int id } && id == current) { cb.SelectedIndex = i; break; }
        }
        void FillStrCombo(ComboBox cb, (string Key, string Label)[] options, string current)
        {
            var available = options.ToList();
            if (!available.Any(o => o.Key == current)) available.Add((current, current));
            foreach (var (key, label) in available)
                cb.Items.Add(new ComboBoxItem { Content = label, Tag = key });
            for (var i = 0; i < cb.Items.Count; i++)
                if (cb.Items[i] is ComboBoxItem { Tag: string k } && k == current) { cb.SelectedIndex = i; break; }
        }

        FillStrCombo(_frequency, Freqs, row != null ? J.Str(row, "frequency") : "");
        FillStrCombo(_action, Store.LinkedActionOptions, row != null ? J.Str(row, "linked_action") : "");
        FillStrCombo(_learnMethod, new[] { ("", "Aucune méthode") }.Concat(Store.LearnMethodOptions).ToArray(),
            row != null ? J.Str(row, "learn_method") : "");

        if (isNew)
        {
            foreach (var (key, label) in new[]
            {
                ("tasks", "Tâche"), ("events", "Événement"),
                ("repeat_tasks", "Tâche récurrente"), ("repeat_events", "Événement récurrent"),
            }) _entityType.Items.Add(new ComboBoxItem { Content = label, Tag = key });
            _entityType.SelectedIndex = Array.FindIndex(new[] { "tasks", "events", "repeat_tasks", "repeat_events" }, x => x == taskTable);
            _entityType.SelectionChanged += (_, _) =>
            {
                if (_entityType.SelectedItem is ComboBoxItem { Tag: string selected })
                {
                    _entityTypeKey = selected;
                    if (!selected.Contains("repeat", StringComparison.Ordinal)) _frequency.SelectedIndex = 0;
                    var lumaVisible = _store.TaskFieldIsVisible("allow_luma_to_do_it") && (selected is "tasks" or "repeat_tasks");
                    _allowLumaToDoIt.Visibility = lumaVisible ? Visibility.Visible : Visibility.Collapsed;
                    if (_lumaCard != null) _lumaCard.Visibility = lumaVisible ? Visibility.Visible : Visibility.Collapsed;
                    ConfigureRecurrenceControls();
                }
            };
        }
        else _entityType.Visibility = Visibility.Collapsed;

        // Pré-remplit depuis la ligne existante
        if (row != null)
        {
            _title.Text = J.Str(row, "title");
            _body.Text = J.Str(row, "text_body");
            _comments.Text = J.Str(row, "comments");
            _isDone.IsChecked = J.RowDone(row, table);
            _isHomework.IsChecked = J.Bool(row, "is_homework");
            _allowLumaToDoIt.IsChecked = J.Bool(row, "allow_luma_to_do_it");
            _pushTasks.IsChecked = J.Bool(row, "push_tasks");
            _remind.IsChecked = J.Bool(row, "remind");
            if (J.Date(row, "remind_date") is { } rd) { _hasDate.IsChecked = true; _datePicker.Date = new DateTimeOffset(rd); }
            var totalDur = J.Int(row, "duration");
            _durHours.Value = totalDur / 60;
            _durMinutes.Value = totalDur % 60;
            LoadPeriodRanges(row["periods"], _includedRanges);
            LoadPeriodRanges(row["excludes_periods"], _excludedRanges);
        }

        _hasDate.Checked += (_, _) => _datePicker.Visibility = Visibility.Visible;
        _hasDate.Unchecked += (_, _) => _datePicker.Visibility = Visibility.Collapsed;

        // Sections en cartes
        var root = new StackPanel { Spacing = 14, MinWidth = 460 };

        var card1 = UiKit.Card(14);
        var p1 = new StackPanel { Spacing = 10 };
        p1.Children.Add(SectionLabel("Tâche"));
        if (isNew) p1.Children.Add(_entityType);
        p1.Children.Add(_title); p1.Children.Add(_body);
        var checks1 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
        checks1.Children.Add(_isDone); checks1.Children.Add(_isHomework); checks1.Children.Add(_pushTasks);
        _isDone.Visibility = _table.Contains("repeat") ? Visibility.Collapsed : Visibility.Visible;
        p1.Children.Add(checks1);
        UiKit.SetCardContent(card1, p1); root.Children.Add(card1);

        if (_allowLumaToDoIt.Visibility == Visibility.Visible)
        {
            var lumaCard = UiKit.Card(14);
            var lumaContent = new StackPanel { Spacing = 8 };
            lumaContent.Children.Add(SectionLabel("Luma"));
            lumaContent.Children.Add(_allowLumaToDoIt);
            lumaContent.Children.Add(new TextBlock
            {
                Text = "Autorise Luma à réaliser l’action décrite par cette tâche. Cela ne la marque pas comme terminée.",
                TextWrapping = TextWrapping.Wrap, Opacity = 0.72,
            });
            UiKit.SetCardContent(lumaCard, lumaContent); root.Children.Add(lumaCard);
            _lumaCard = lumaCard;
        }

        var card2 = UiKit.Card(14);
        var p2 = new StackPanel { Spacing = 10 };
        p2.Children.Add(SectionLabel("Planification"));
        p2.Children.Add(_hasDate); p2.Children.Add(_datePicker); p2.Children.Add(_remind);
        p2.Children.Add(_frequency); p2.Children.Add(_recurrenceExtras);
        var durRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        durRow.Children.Add(_durHours); durRow.Children.Add(_durMinutes);
        p2.Children.Add(durRow);
        UiKit.SetCardContent(card2, p2); root.Children.Add(card2);

        var card3 = UiKit.Card(14);
        var p3 = new StackPanel { Spacing = 10 };
        p3.Children.Add(SectionLabel("Organisation"));
        p3.Children.Add(_subject); p3.Children.Add(_chapter); p3.Children.Add(_method);
        p3.Children.Add(_priority); p3.Children.Add(_attention); p3.Children.Add(_flag);
        p3.Children.Add(_label); p3.Children.Add(_action); p3.Children.Add(_learnMethod);
        UiKit.SetCardContent(card3, p3); root.Children.Add(card3);

        var card4 = UiKit.Card(14);
        var p4 = new StackPanel { Spacing = 10 };
        p4.Children.Add(SectionLabel("Notes"));
        p4.Children.Add(_comments);
        UiKit.SetCardContent(card4, p4); root.Children.Add(card4);

        root.Children.Add(_error);
        Content = new ScrollViewer { Content = root, MaxHeight = 560 };

        ConfigureRecurrenceControls();

        PrimaryButtonClick += OnSave;
        Opened += (_, _) => PopulateLookups();
    }

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text, FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 13, Foreground = UiKit.Accent,
    };

    private int SelectedId(ComboBox cb)
    {
        for (var i = 0; i < cb.Items.Count; i++)
            if (ReferenceEquals(cb.Items[i], cb.SelectedItem) && cb.SelectedItem is ComboBoxItem { Tag: int id })
                return id;
        return 0;
    }

    private string SelectedStr(ComboBox cb) =>
        cb.SelectedItem is ComboBoxItem { Tag: string s } ? s : "";

    private void PopulateLookups()
    {
        void Fill(ComboBox cb, IEnumerable<(int Id, string Name)> options, int current)
        {
            cb.Items.Clear();
            cb.Items.Add(new ComboBoxItem { Content = "—", Tag = 0 });
            foreach (var (id, name) in options) cb.Items.Add(new ComboBoxItem { Content = name, Tag = id });
            for (var i = 0; i < cb.Items.Count; i++)
                if (cb.Items[i] is ComboBoxItem { Tag: int id } && id == current) { cb.SelectedIndex = i; break; }
        }

        var row = _row;
        var subjectId = row != null ? J.Int(row, "subject_id") : 0;
        var chapterId = row != null ? J.Int(row, "chapter_id") : 0;

        // Matière / chapitre viennent du store (tables subjects_data).
        Fill(_subject, _store.Subjects.Select(s => (J.Int(s, "subject_id"), J.Str(s, "subject_name"))), subjectId);
        var selSubject = _subject.SelectedItem is ComboBoxItem { Tag: int sid } ? sid : subjectId;
        Fill(_chapter,
            _store.Chapters.Where(c => selSubject == 0 || J.Int(c, "subject_id") == selSubject)
                .Select(c => (J.Int(c, "lesson_id"), J.Str(c, "lesson_name"))),
            chapterId);

        // Lookups viennent de meta (tasks meta endpoint).
        Fill(_method, _store.LookupOptions("methods", "method_id").Select(o => (o.Id, o.Name)), row != null ? J.Int(row, "methods_id") : 0);
        Fill(_priority, _store.LookupOptions("priorities", "priority_id").Select(o => (o.Id, o.Name)), row != null ? J.Int(row, "priority_id") : 0);
        Fill(_attention, _store.LookupOptions("attention", "attention_level_id").Select(o => (o.Id, o.Name)), row != null ? J.Int(row, "attention_level_id") : 0);
        Fill(_flag, _store.LookupOptions("flags", "flag_id").Select(o => (o.Id, o.Name)), row != null ? J.Int(row, "flags_id") : 0);
        Fill(_label, _store.LookupOptions("labels", "label_id").Select(o => (o.Id, o.Name)), row != null ? J.Int(row, "labels_id") : 0);
    }

    private JsonObject BuildFields()
    {
        var hasDate = _hasDate.IsChecked == true;
        DateTimeOffset? remindDate = hasDate ? _datePicker.Date : null;
        var fields = new JsonObject
        {
            ["title"] = _title.Text.Trim(),
            ["text_body"] = _body.Text,
            ["comments"] = _comments.Text,
            ["is_homework"] = _isHomework.IsChecked == true ? 1 : 0,
            ["push_tasks"] = _pushTasks.IsChecked == true ? 1 : 0,
            ["remind"] = _remind.IsChecked == true ? 1 : 0,
            ["subject_id"] = SelectedId(_subject),
            ["chapter_id"] = SelectedId(_chapter),
            ["methods_id"] = SelectedId(_method),
            ["priority_id"] = SelectedId(_priority),
            ["attention_level_id"] = SelectedId(_attention),
            ["flags_id"] = SelectedId(_flag),
            ["labels_id"] = SelectedId(_label),
            ["linked_action"] = SelectedStr(_action),
            ["learn_method"] = SelectedStr(_learnMethod),
            ["frequency"] = SelectedStr(_frequency),
            ["duration"] = (int)(_durHours.Value ?? 0) * 60 + (int)(_durMinutes.Value ?? 0),
            // Keep the calendar day chosen in Windows. Converting local
            // midnight to UTC can silently move a recurring anchor a day back.
            ["remind_date"] = remindDate?.ToString("yyyy-MM-dd'T'00:00:00'Z'", System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
        if ((_entityTypeKey is "tasks" or "repeat_tasks") && _store.TaskFieldIsVisible("allow_luma_to_do_it"))
            fields["allow_luma_to_do_it"] = _allowLumaToDoIt.IsChecked == true ? 1 : 0;
        // Repeat rows track done per occurrence — no is_done column.
        var repeat = EffectiveTable.Contains("repeat", StringComparison.Ordinal);
        if (!repeat) fields["is_done"] = _isDone.IsChecked == true ? 1 : 0;
        if (repeat)
        {
            fields["periods"] = RangesJson(_includedRanges);
            fields["excludes_periods"] = RangesJson(_excludedRanges);
        }
        // Hidden preferences are frontend-only. Omitting these columns keeps
        // existing values untouched when the user edits another task field.
        foreach (var (preferenceKey, _) in Store.TaskFieldOptions)
        {
            if (!_store.TaskFieldIsVisible(preferenceKey))
                fields.Remove(preferenceKey == "reminder" ? "remind" : preferenceKey);
        }
        return fields;
    }

    private async void OnSave(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) { args.Cancel = true; _error.IsOpen = true; _error.Message = "Le titre est requis."; return; }
        args.Cancel = true; // on ferme manuellement après le save
        _error.IsOpen = false;
        try
        {
            var fields = BuildFields();
            var taskTable = EffectiveTable;
            if (_row == null)
                await _store.CreateTaskAsync(taskTable, fields);
            else
                await _store.UpdateTaskAsync(_table, J.Int(_row, "task_id"), fields);
            Hide();
        }
        catch (Exception ex)
        {
            _error.IsOpen = true; _error.Message = ex.Message;
        }
    }

    private string EffectiveTable => _row == null ? _entityTypeKey : _table;

    private void ConfigureRecurrenceControls()
    {
        var repeat = EffectiveTable.Contains("repeat", StringComparison.Ordinal);
        _frequency.Visibility = repeat && _store.TaskFieldIsVisible("frequency") ? Visibility.Visible : Visibility.Collapsed;
        _recurrenceExtras.Visibility = repeat && (_store.TaskFieldIsVisible("periods") || _store.TaskFieldIsVisible("excludes_periods")) ? Visibility.Visible : Visibility.Collapsed;
        _isDone.Visibility = repeat ? Visibility.Collapsed : Visibility.Visible;
        if (repeat)
        {
            _hasDate.IsChecked = true;
            _hasDate.IsEnabled = false;
            _datePicker.Visibility = _store.TaskFieldIsVisible("remind_date") ? Visibility.Visible : Visibility.Collapsed;
            if (_row == null && SelectedStr(_frequency).Length == 0)
                _frequency.SelectedIndex = Array.FindIndex(Freqs, item => item.Key == "weekly");
            if (_recurrenceExtras.Children.Count == 0) BuildPeriodEditors();
        }
        else
        {
            _hasDate.IsEnabled = true;
            _datePicker.Visibility = _hasDate.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void BuildPeriodEditors()
    {
        _recurrenceExtras.Children.Clear();
        _recurrenceExtras.Children.Add(new TextBlock
        {
            Text = "Périodes à inclure ou exclure · chaque plage utilise une date de début et une date de fin.",
            FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        AddRangeEditor("Périodes incluses", _includedRanges);
        AddRangeEditor("Périodes exclues", _excludedRanges);
    }

    private void AddRangeEditor(string title, List<(DatePicker Start, DatePicker End)> ranges)
    {
        var section = new StackPanel { Spacing = 7 };
        section.Visibility = ReferenceEquals(ranges, _includedRanges)
            ? (_store.TaskFieldIsVisible("periods") ? Visibility.Visible : Visibility.Collapsed)
            : (_store.TaskFieldIsVisible("excludes_periods") ? Visibility.Visible : Visibility.Collapsed);
        section.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
        var list = new StackPanel { Spacing = 6 };
        void Render()
        {
            list.Children.Clear();
            foreach (var range in ranges.ToArray())
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                range.Start.Header = "Du"; range.End.Header = "Au";
                row.Children.Add(range.Start); Grid.SetColumn(range.End, 1); row.Children.Add(range.End);
                var remove = new Button { Content = "Retirer", VerticalAlignment = VerticalAlignment.Bottom };
                remove.Click += (_, _) => { ranges.Remove(range); Render(); };
                Grid.SetColumn(remove, 2); row.Children.Add(remove);
                list.Children.Add(row);
            }
        }
        var add = new Button { Content = "+ Ajouter une plage", HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12 };
        add.Click += (_, _) =>
        {
            var start = DateTimeOffset.Now.Date;
            ranges.Add((new DatePicker { Date = start }, new DatePicker { Date = start }));
            Render();
        };
        section.Children.Add(list); section.Children.Add(add); _recurrenceExtras.Children.Add(section); Render();
    }

    private static void LoadPeriodRanges(JsonNode? raw, List<(DatePicker Start, DatePicker End)> target)
    {
        target.Clear();
        if (raw is JsonValue value && value.TryGetValue<string>(out var text))
        {
            try { raw = JsonNode.Parse(text); } catch { return; }
        }
        if (raw is not JsonArray array) return;
        foreach (var item in array)
        {
            var start = ""; var end = "";
            if (item is JsonArray pair && pair.Count >= 2)
            { start = pair[0]?.ToString() ?? ""; end = pair[1]?.ToString() ?? ""; }
            else if (item is JsonObject obj)
            { start = J.Str(obj, "start"); end = J.Str(obj, "end"); }
            if (DateTimeOffset.TryParse(start, out var from) && DateTimeOffset.TryParse(end, out var to))
                target.Add((new DatePicker { Date = from }, new DatePicker { Date = to }));
        }
    }

    private static JsonArray RangesJson(IEnumerable<(DatePicker Start, DatePicker End)> ranges)
    {
        var array = new JsonArray();
        foreach (var (start, end) in ranges)
        {
            var from = start.Date.Date; var to = end.Date.Date;
            if (to < from) (from, to) = (to, from);
            array.Add(new JsonArray(JsonValue.Create(from.ToString("yyyy-MM-dd")), JsonValue.Create(to.ToString("yyyy-MM-dd"))));
        }
        return array;
    }
}
