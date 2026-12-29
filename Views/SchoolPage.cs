using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// ÉcoleDirecte — lecture des miroirs filtrés, alimentés depuis les appareils
/// qui se connectent directement à ED. Aucune identité ni session ED ne passe
/// par cette page.
public sealed class SchoolPage : LumarisPage
{
    private readonly StackPanel _content;
    private readonly StackPanel _tabs;
    private readonly InfoBar _error;
    private int _section;
    private bool _loading;
    private List<JsonObject> _marks = new();
    private List<HomeworkItem> _homeworks = new();
    private List<JsonObject> _cancelled = new();
    private List<JsonObject> _modified = new();
    private string _notesLayout = "list";
    private string _notesSort = "gradeDate";
    private string _homeworkGrouping = "day";

    private sealed record HomeworkItem(string Id, string Date, string Title, string Subject, string Type, string Body, bool Done);

    public SchoolPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 20), Spacing = 12 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = "ÉcoleDirecte", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center,
        });
        var refresh = new Button { Content = "↻", FontSize = 16, Width = 40, Height = 40, Padding = new Thickness(0) };
        refresh.Click += async (_, _) => await LoadAsync();
        Grid.SetColumn(refresh, 1); header.Children.Add(refresh);
        root.Children.Add(header);
        root.Children.Add(new TextBlock
        {
            Text = "Données synchronisées et filtrées dans Lumaris. Les devoirs marqués ici seront envoyés à ÉcoleDirecte lors de la prochaine synchronisation iPhone.",
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText,
        });

        _tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        root.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _tabs });
        _error = UiKit.ErrorBar(null); root.Children.Add(_error);
        _content = new StackPanel { Spacing = 8 }; root.Children.Add(_content);
        BuildTabs();
        Rebuild();
        Loaded += async (_, _) => await LoadAsync();
    }

    private void BuildTabs()
    {
        _tabs.Children.Clear();
        var labels = new[] { "Notes", "Devoirs", "Annulés / modifiés" };
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var button = new Button
            {
                Content = labels[i], Padding = new Thickness(14, 7, 14, 7), CornerRadius = new CornerRadius(14),
                Background = _section == i ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = _section == i ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            button.Click += (_, _) => { _section = index; BuildTabs(); Rebuild(); };
            _tabs.Children.Add(button);
        }
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _error.IsOpen = false;
        Rebuild();
        var failures = new List<string>();
        try
        {
            async Task<JsonObject?> Fetch(string label, Func<Task<JsonObject>> request)
            {
                try { return await request(); }
                catch (Exception ex) { failures.Add($"{label} : {ex.Message}"); return null; }
            }

            var marksTask = Fetch("Notes", () => Api.EdGetAsync("marks"));
            var homeworkTask = Fetch("Devoirs", () => Api.EdGetAsync("homeworks", new Dictionary<string, string> { ["filter"] = "true" }));
            var timetableTask = Fetch("Planning", () => Api.EdGetAsync("timetable", new Dictionary<string, string> { ["filter"] = "true" }));
            var preferencesTask = Fetch("Préférences", Api.WorkspacePrefsAsync);
            await Task.WhenAll(marksTask, homeworkTask, timetableTask, preferencesTask);

            var marks = await marksTask;
            _marks = marks == null ? new() : J.Objects(marks["marks"]);
            var homework = await homeworkTask;
            _homeworks = homework == null ? new() : ParseHomeworks(homework);
            var timetable = await timetableTask;
            _cancelled = timetable == null ? new() : J.Objects(timetable["cancelledNext3Months"]);
            _modified = timetable == null ? new() : J.Objects(timetable["modifiedNext3Months"]);
            var preferences = await preferencesTask;
            if (preferences?["app.settings.display"] is JsonObject entry && entry["value"] is JsonObject display)
            {
                _notesLayout = J.Str(display, "notesLayout") == "subject" ? "table" : "list";
                _notesSort = J.Str(display, "notesSort") == "addedAt" ? "addedAt" : "gradeDate";
                var grouping = J.Str(display, "homeworkGrouping");
                _homeworkGrouping = grouping is "subject" or "type" ? grouping : "day";
            }
            if (failures.Count > 0)
            {
                _error.IsOpen = true;
                _error.Message = string.Join("  ·  ", failures);
            }
        }
        finally
        {
            _loading = false;
            Rebuild();
        }
    }

    private static List<HomeworkItem> ParseHomeworks(JsonObject response)
    {
        var data = response["data"] as JsonObject;
        if (data == null && response["homeworks"] is JsonObject full)
            data = full["json"]?["data"] as JsonObject;
        if (data == null) return new();

        var result = new List<HomeworkItem>();
        foreach (var (date, value) in data)
        {
            foreach (var row in J.Objects(value))
            {
                var nested = J.Dict(row["aFaire"]);
                var title = First(row, "title", "devoir", "libelle", "matiereEnseignee");
                if (title.Length == 0) title = "Devoir";
                var subject = First(row, "matiereEnseignee", "matiere", "subject");
                if (subject.Length == 0 && row["matiere"] is JsonObject subjectObj)
                    subject = First(subjectObj, "libelle", "nom");
                var body = First(row, "contenu", "description", "commentaire", "texte", "detail", "body");
                if (body.Length == 0) body = First(nested, "contenu", "description", "commentaire", "texte", "detail");
                var id = First(row, "idDevoir", "id_devoir", "id");
                var type = First(row, "type", "typeDevoir", "nature");
                if (type.Length == 0) type = "Devoir";
                var done = J.Bool(row, "fait") || J.Bool(nested, "fait");
                result.Add(new HomeworkItem(id, date, title, subject, type, body, done));
            }
        }
        return result.OrderBy(x => x.Date, StringComparer.Ordinal).ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string First(JsonNode? node, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = J.Str(node, key).Trim();
            if (value.Length > 0) return value;
        }
        return "";
    }

    private void Rebuild()
    {
        _content.Children.Clear();
        if (_loading)
        {
            _content.Children.Add(new ProgressRing { Width = 28, Height = 28, IsActive = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 30) });
            return;
        }
        if (_section == 0) BuildMarks();
        else if (_section == 1) BuildHomeworks();
        else BuildTimetableChanges();
    }

    private void BuildMarks()
    {
        var add = new Button { Content = "+ Ajouter une note manuelle", HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += async (_, _) => await EditMarkAsync(null);
        _content.Children.Add(add);
        if (_marks.Count == 0)
        {
            _content.Children.Add(UiKit.EmptyState("Aucune note synchronisée", "Les notes ÉcoleDirecte apparaîtront après une synchronisation depuis un appareil connecté."));
            return;
        }
        var ordered = OrderMarks(_marks);
        if (_notesLayout == "table")
        {
            foreach (var group in ordered.GroupBy(mark => First(mark, "matiere") is { Length: > 0 } subject ? subject : "Matière inconnue"))
            {
                _content.Children.Add(UiKit.GroupHeader(group.Key, group.Count()));
                var rows = new StackPanel { Spacing = 5 };
                var heading = new Grid { ColumnSpacing = 12, Margin = new Thickness(10, 0, 10, 2) };
                heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                heading.Children.Add(new TextBlock { Text = "Évaluation", FontSize = 10, Foreground = UiKit.SecondaryText });
                var gradeHeading = new TextBlock { Text = "Note", FontSize = 10, Foreground = UiKit.SecondaryText, TextAlignment = TextAlignment.Right };
                Grid.SetColumn(gradeHeading, 1); heading.Children.Add(gradeHeading); rows.Children.Add(heading);
                foreach (var row in group) rows.Children.Add(MarkTableRow(row));
                var card = UiKit.Card(10); UiKit.SetCardContent(card, rows); _content.Children.Add(card);
            }
            return;
        }
        foreach (var mark in ordered)
        {
            var row = mark;
            var period = PeriodLabel(J.Str(row, "periode"));
            var score = J.Str(row, "note");
            var maximum = J.Str(row, "note_sur");
            var card = UiKit.Card(13);
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var body = new StackPanel { Spacing = 3 };
            body.Children.Add(new TextBlock { Text = First(row, "matiere") is { Length: > 0 } subject ? subject : "Matière inconnue", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
            var title = First(row, "titre");
            if (title.Length > 0) body.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
            var meta = new[] { period, J.FmtDate(J.Date(row, "date")), J.Str(row, "source") == "manual" ? "Manuelle" : "ÉcoleDirecte" };
            body.Children.Add(new TextBlock { Text = string.Join("  ·  ", meta.Where(x => x.Length > 0)), FontSize = 11, Foreground = UiKit.SecondaryText });
            Grid.SetColumn(body, 0); grid.Children.Add(body);
            var grade = new TextBlock { Text = maximum.Length > 0 ? $"{score} / {maximum}" : score, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.Accent, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(grade, 1); grid.Children.Add(grade);
            UiKit.SetCardContent(card, grid);
            card.ContextFlyout = MarkMenu(row);
            card.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(card).Properties.IsRightButtonPressed) return;
                ShowMarkDetail(row);
            };
            _content.Children.Add(card);
        }
    }

    private List<JsonObject> OrderMarks(IEnumerable<JsonObject> marks) => marks
        .OrderByDescending(mark => _notesSort == "addedAt"
            ? J.Date(mark, "date_saisie") ?? J.Date(mark, "date") ?? DateTime.MinValue
            : J.Date(mark, "date") ?? J.Date(mark, "date_saisie") ?? DateTime.MinValue)
        .ThenBy(mark => First(mark, "matiere"), StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    private UIElement MarkTableRow(JsonObject mark)
    {
        var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(9, 6, 9, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Spacing = 2 };
        left.Children.Add(new TextBlock { Text = First(mark, "titre") is { Length: > 0 } title ? title : "Évaluation", FontSize = 13, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        left.Children.Add(new TextBlock { Text = string.Join("  ·  ", new[] { J.FmtDate(J.Date(mark, "date")), PeriodLabel(J.Str(mark, "periode")), J.Str(mark, "source") == "manual" ? "Manuelle" : "ÉcoleDirecte" }.Where(value => value.Length > 0)), FontSize = 10, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        row.Children.Add(left);
        var score = J.Str(mark, "note"); var max = J.Str(mark, "note_sur");
        var grade = new TextBlock { Text = max.Length > 0 ? $"{score} / {max}" : score, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.Accent, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(grade, 1); row.Children.Add(grade);
        var card = UiKit.Card(3, 8); UiKit.SetCardContent(card, row); card.ContextFlyout = MarkMenu(mark);
        card.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(card).Properties.IsRightButtonPressed) ShowMarkDetail(mark); };
        return card;
    }

    private MenuFlyout MarkMenu(JsonObject mark)
    {
        var menu = new MenuFlyout();
        if (J.Str(mark, "source") == "manual")
        {
            var edit = new MenuFlyoutItem { Text = "Modifier" };
            edit.Click += async (_, _) => await EditMarkAsync(mark);
            var delete = new MenuFlyoutItem { Text = "Supprimer" };
            delete.Click += async (_, _) => await DeleteMarkAsync(mark);
            menu.Items.Add(edit); menu.Items.Add(delete);
        }
        else
        {
            menu.Items.Add(new MenuFlyoutItem { Text = "Note ÉcoleDirecte · lecture seule", IsEnabled = false });
        }
        return menu;
    }

    private void ShowMarkDetail(JsonObject mark)
    {
        var stack = new StackPanel { Spacing = 8, MinWidth = 380 };
        void Field(string title, string value)
        {
            if (value.Length == 0) return;
            stack.Children.Add(new TextBlock { Text = title, FontSize = 11, Foreground = UiKit.SecondaryText });
            stack.Children.Add(new TextBlock { Text = value, FontSize = 14, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        }
        Field("Matière", J.Str(mark, "matiere")); Field("Évaluation", J.Str(mark, "titre"));
        Field("Note", J.Str(mark, "note") + (J.Str(mark, "note_sur").Length > 0 ? " / " + J.Str(mark, "note_sur") : ""));
        Field("Coefficient", J.Str(mark, "coefficient")); Field("Période", PeriodLabel(J.Str(mark, "periode")));
        Field("Date", J.FmtDate(J.Date(mark, "date"))); Field("Ajoutée le", J.FmtDate(J.Date(mark, "date_saisie")));
        Field("Moyenne de classe", J.Str(mark, "classe_moyenne")); Field("Commentaire", J.Str(mark, "commentaire"));
        var dialog = new ContentDialog { Title = "Détail de la note", Content = stack, CloseButtonText = "Fermer", XamlRoot = XamlRoot };
        _ = dialog.ShowAsync();
    }

    private static string PeriodLabel(string period) => period switch
    {
        "trimestre1" => "Trimestre 1", "trimestre2" => "Trimestre 2", "trimestre3" => "Trimestre 3",
        "semestre1" => "Semestre 1", "semestre2" => "Semestre 2", "examen_blanc" => "Examen blanc",
        "annee" => "Année", _ => period,
    };

    private async Task EditMarkAsync(JsonObject? mark)
    {
        var isNew = mark == null;
        var subject = new TextBox { Header = "Matière", Text = isNew ? "" : J.Str(mark, "matiere") };
        var title = new TextBox { Header = "Évaluation", Text = isNew ? "" : J.Str(mark, "titre") };
        var score = new TextBox { Header = "Note", Text = isNew ? "" : J.Str(mark, "note") };
        var maximum = new TextBox { Header = "Sur", Text = isNew ? "20" : J.Str(mark, "note_sur") };
        var coefficient = new TextBox { Header = "Coefficient", Text = isNew ? "1" : J.Str(mark, "coefficient") };
        var period = new ComboBox { Header = "Période", HorizontalAlignment = HorizontalAlignment.Stretch };
        var periods = new[] { ("trimestre1", "Trimestre 1"), ("trimestre2", "Trimestre 2"), ("trimestre3", "Trimestre 3"), ("semestre1", "Semestre 1"), ("semestre2", "Semestre 2"), ("examen_blanc", "Examen blanc"), ("annee", "Année") };
        foreach (var (key, label) in periods) period.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        var selectedPeriod = isNew ? "trimestre1" : J.Str(mark, "periode");
        period.SelectedIndex = Math.Max(0, Array.FindIndex(periods, p => p.Item1 == selectedPeriod));
        var date = new DatePicker { Header = "Date de la note", Date = (!isNew && J.Date(mark, "date") is { } d) ? new DateTimeOffset(d) : DateTimeOffset.Now };
        var comment = new TextBox { Header = "Commentaire", Text = isNew ? "" : J.Str(mark, "commentaire"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 70 };
        var error = UiKit.ErrorBar(null);
        var form = new StackPanel { Spacing = 10, MinWidth = 420, Children = { subject, title, score, maximum, coefficient, period, date, comment, error } };
        var dlg = new ContentDialog { Title = isNew ? "Ajouter une note" : "Modifier la note manuelle", Content = new ScrollViewer { Content = form, MaxHeight = 560 }, PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot };
        dlg.PrimaryButtonClick += async (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(subject.Text) || string.IsNullOrWhiteSpace(score.Text))
            { args.Cancel = true; error.IsOpen = true; error.Message = "La matière et la note sont requises."; return; }
            args.Cancel = true; error.IsOpen = false;
            try
            {
                var fields = new JsonObject
                {
                    ["matiere"] = subject.Text.Trim(), ["titre"] = title.Text.Trim(), ["note"] = score.Text.Trim(),
                    ["note_sur"] = maximum.Text.Trim(), ["coefficient"] = coefficient.Text.Trim(),
                    ["periode"] = (period.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "trimestre1",
                    ["date"] = date.Date.ToString("yyyy-MM-dd"), ["date_saisie"] = DateTime.Now.ToString("yyyy-MM-dd"),
                    ["commentaire"] = comment.Text,
                };
                await Api.EdMarkSaveAsync(isNew ? "create" : "update", fields, isNew ? 0 : J.Int(mark, "mark_id"));
                dlg.Hide(); await LoadAsync();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dlg.ShowAsync();
    }

    private async Task DeleteMarkAsync(JsonObject mark)
    {
        var confirm = new ContentDialog { Title = "Supprimer cette note manuelle ?", Content = J.Str(mark, "titre"), PrimaryButtonText = "Supprimer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            await Api.EdPostAsync("marks", new JsonObject { ["action"] = "delete", ["mark_id"] = J.Int(mark, "mark_id") });
            await LoadAsync();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private void BuildHomeworks()
    {
        if (_homeworks.Count == 0)
        {
            _content.Children.Add(UiKit.EmptyState("Aucun devoir", "Les devoirs apparaîtront après une synchronisation ÉcoleDirecte depuis un appareil."));
            return;
        }
        var groups = _homeworkGrouping switch
        {
            "subject" => _homeworks.GroupBy(item => item.Subject.Length > 0 ? item.Subject : "Matière inconnue").OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase),
            "type" => _homeworks.GroupBy(item => item.Type).OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase),
            _ => _homeworks.GroupBy(item => item.Date.Length > 0 ? item.Date : "sans-date").OrderBy(group => group.Key, StringComparer.Ordinal),
        };
        foreach (var group in groups)
        {
            var label = _homeworkGrouping switch
            {
                "subject" => group.Key,
                "type" => group.Key,
                _ => group.Key == "sans-date" ? "Sans date" : DisplayDate(group.Key),
            };
            _content.Children.Add(UiKit.GroupHeader(label, group.Count()));
            foreach (var homework in group.OrderBy(item => item.Date, StringComparer.Ordinal).ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase))
                _content.Children.Add(HomeworkCard(homework));
        }
    }

    private UIElement HomeworkCard(HomeworkItem homework)
    {
        var card = UiKit.Card(13);
        var stack = new StackPanel { Spacing = 6 };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = homework.Title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        var done = new ToggleSwitch { IsOn = homework.Done, OnContent = "Fait", OffContent = "À faire", MinWidth = 90, VerticalAlignment = VerticalAlignment.Center };
        var updatingDone = false;
        done.Toggled += async (_, _) =>
        {
            if (updatingDone) return;
            if (homework.Id.Length == 0)
            {
                _error.IsOpen = true; _error.Message = "ÉcoleDirecte n’a pas fourni d’identifiant pour ce devoir; cet état ne peut pas être mis en file.";
                updatingDone = true; done.IsOn = homework.Done; updatingDone = false;
                return;
            }
            updatingDone = true; done.IsEnabled = false;
            try { await Api.QueueEdHomeworkDoneAsync(homework.Id, done.IsOn); await LoadAsync(); }
            catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; done.IsOn = homework.Done; }
            finally { done.IsEnabled = true; updatingDone = false; }
        };
        Grid.SetColumn(done, 1); head.Children.Add(done); stack.Children.Add(head);
        var meta = new[] { homework.Subject, DisplayDate(homework.Date), homework.Type == "Devoir" ? "" : homework.Type }.Where(value => value.Length > 0);
        stack.Children.Add(new TextBlock { Text = string.Join("  ·  ", meta), FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        if (homework.Body.Length > 0) stack.Children.Add(RenderHomeworkBody(homework.Body));
        UiKit.SetCardContent(card, stack);
        return card;
    }

    private static UIElement RenderHomeworkBody(string html)
    {
        var text = Regex.Replace(html, "<\\s*(?:strong|b)(?:\\s[^>]*)?>", "**", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "</\\s*(?:strong|b)\\s*>", "**", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<\\s*(?:em|i)(?:\\s[^>]*)?>", "*", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "</\\s*(?:em|i)\\s*>", "*", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<\\s*br\\s*/?\\s*>|</\\s*(?:p|div|li|ul|ol|h[1-6])\\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<\\s*(?:ul|ol)(?:\\s[^>]*)?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<\\s*li(?:\\s[^>]*)?>", "• ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = WebUtility.HtmlDecode(text).Replace("\r", "").Trim();
        var content = new StackPanel { Spacing = 3 };
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var block = new TextBlock { FontSize = 13, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap, MaxWidth = 900 };
            var matches = Regex.Matches(line, @"(\*\*[^*]+\*\*|\*[^*]+\*)");
            var offset = 0;
            foreach (Match match in matches)
            {
                if (match.Index > offset) block.Inlines.Add(new Run { Text = line[offset..match.Index] });
                var value = match.Value;
                var run = new Run { Text = value.StartsWith("**", StringComparison.Ordinal) ? value[2..^2] : value[1..^1] };
                if (value.StartsWith("**", StringComparison.Ordinal)) { var bold = new Bold(); bold.Inlines.Add(run); block.Inlines.Add(bold); }
                else { var italic = new Italic(); italic.Inlines.Add(run); block.Inlines.Add(italic); }
                offset = match.Index + match.Length;
            }
            if (offset < line.Length) block.Inlines.Add(new Run { Text = line[offset..] });
            if (matches.Count == 0) block.Text = line;
            content.Children.Add(block);
        }
        return content;
    }

    private static string DisplayDate(string value) => DateTime.TryParse(value, out var date) ? J.FmtDate(date) : value;

    private void BuildTimetableChanges()
    {
        if (_cancelled.Count == 0 && _modified.Count == 0)
        {
            _content.Children.Add(UiKit.EmptyState("Aucun changement signalé", "Les annulations et modifications du planning seront listées ici pour les trois prochains mois."));
            return;
        }
        if (_cancelled.Count > 0)
        {
            _content.Children.Add(UiKit.GroupHeader("Cours annulés", _cancelled.Count));
            foreach (var c in _cancelled) _content.Children.Add(ChangeCard(c, true));
        }
        if (_modified.Count > 0)
        {
            _content.Children.Add(UiKit.GroupHeader("Cours modifiés", _modified.Count));
            foreach (var c in _modified) _content.Children.Add(ChangeCard(c, false));
        }
    }

    private UIElement ChangeCard(JsonObject course, bool cancelled)
    {
        var card = UiKit.Card(13);
        var stack = new StackPanel { Spacing = 5 };
        var title = First(course, "subject", "matiere", "matiereEnseignee");
        var date = DisplayDate(J.Str(course, "date"));
        var time = string.Join(" – ", new[] { J.Str(course, "horaireDebut"), J.Str(course, "horaireFin") }.Where(x => x.Length > 0));
        stack.Children.Add(new TextBlock { Text = title.Length == 0 ? "Cours" : title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
        stack.Children.Add(new TextBlock { Text = string.Join("  ·  ", new[] { date, time }.Where(x => x.Length > 0)), FontSize = 11, Foreground = UiKit.SecondaryText });
        if (cancelled)
            stack.Children.Add(new TextBlock { Text = "Annulé", FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(255, 0xEF, 0x53, 0x50)) });
        else
        {
            var changed = J.AsArray(course["changedFields"]).Select(n => n?.ToString().Trim('"') ?? "").Where(s => s.Length > 0).ToArray();
            var before = J.Dict(course["before"]); var after = J.Dict(course["after"]);
            if (changed.Length > 0)
                stack.Children.Add(new TextBlock { Text = "Modifié : " + string.Join(", ", changed.Select(ChangeLabel)), FontSize = 12, Foreground = UiKit.Accent, TextWrapping = TextWrapping.Wrap });
            var oldTime = string.Join(" – ", new[] { J.Str(before, "horaireDebut"), J.Str(before, "horaireFin") }.Where(x => x.Length > 0));
            var newTime = string.Join(" – ", new[] { J.Str(after, "horaireDebut"), J.Str(after, "horaireFin") }.Where(x => x.Length > 0));
            if (oldTime.Length > 0 && newTime.Length > 0 && oldTime != newTime)
                stack.Children.Add(new TextBlock { Text = $"Horaire : {oldTime} → {newTime}", FontSize = 12, Foreground = UiKit.SecondaryText });
            if (J.Str(after, "salle") is { Length: > 0 } room)
                stack.Children.Add(new TextBlock { Text = "Salle : " + room, FontSize = 12, Foreground = UiKit.SecondaryText });
        }
        UiKit.SetCardContent(card, stack);
        return card;
    }

    private static string ChangeLabel(string key) => key switch
    {
        "date" => "date", "horaireDebut" or "horaireFin" => "horaire", "subject" => "matière",
        "salle" => "salle", "isAnnule" => "statut", _ => key,
    };
}
