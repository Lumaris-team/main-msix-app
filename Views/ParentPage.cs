using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Read-only parent shell. It owns its own small navigation so the student
/// NavigationView (account/settings and write actions) stays hidden.
public sealed class ParentPage : LumarisPage
{
    private readonly StackPanel _content = new() { Spacing = 12 };
    private readonly InfoBar _error = UiKit.ErrorBar(null);
    private readonly ScrollViewer _shell = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private JsonObject? _timetable;
    private List<JsonObject> _marks = new();
    private int _section;
    private int _weekOffset;
    private bool _loading;

    public ParentPage()
    {
        var root = new StackPanel { Padding = new Thickness(24), Spacing = 14 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Espace parents", FontSize = 30, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var refresh = new Button { Content = "↻", FontSize = 18, Width = 40, Height = 40, Padding = new Thickness(0) };
        refresh.Click += async (_, _) => await LoadAsync();
        var logout = new Button { Content = "Déconnexion", Padding = new Thickness(13, 8, 13, 8) };
        logout.Click += (_, _) => Auth.SignOut();
        actions.Children.Add(refresh); actions.Children.Add(logout); Grid.SetColumn(actions, 1); header.Children.Add(actions); root.Children.Add(header);

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (label, index) in new[] { ("Accueil", 0), ("Planning", 1), ("Notes", 2), ("Luma", 3) })
        {
            var tab = index;
            var button = new Button { Content = label, Padding = new Thickness(16, 8, 16, 8), CornerRadius = new CornerRadius(16) };
            button.Click += (_, _) => SelectSection(tab);
            tabs.Children.Add(button);
        }
        root.Children.Add(tabs); root.Children.Add(_error); root.Children.Add(_content); _shell.Content = root; Content = _shell;
        Loaded += async (_, _) => await LoadAsync();
    }

    private void SelectSection(int section)
    {
        _section = section;
        if (section == 3)
        {
            Content = new LumaPage(parentReadOnly: true, onExit: () =>
            {
                _section = 0;
                Content = _shell;
                Render();
            });
            return;
        }
        Content = _shell;
        Render();
    }

    private List<JsonObject> Courses => J.Objects(_timetable?["coursesNext3Months"]);
    private List<JsonObject> Cancelled => J.Objects(_timetable?["cancelledNext3Months"]);
    private List<JsonObject> Modified => J.Objects(_timetable?["modifiedNext3Months"]);
    private static string Subject(JsonNode? row) => new[] { "matiereEnseignee", "subject", "matiere", "libelle" }.Select(k => J.Str(row, k)).FirstOrDefault(s => s.Length > 0) ?? "Cours";
    private static string Time(JsonNode? row, string key)
    {
        var value = J.Str(row, key);
        return value.Length > 1 && value[0] == '0' && value[1] != ':' ? value[1..] : value;
    }
    private static string DateKey(DateTime date) => date.ToString("yyyy-MM-dd");
    private List<JsonObject> CoursesOn(DateTime date) => Courses.Where(c => J.Str(c, "date").StartsWith(DateKey(date), StringComparison.Ordinal)).OrderBy(c => J.Str(c, "horaireDebut"), StringComparer.Ordinal).ToList();

    private async Task LoadAsync()
    {
        if (_loading) return; _loading = true; _error.IsOpen = false;
        try
        {
            var timetable = await Api.EdGetAsync("timetable", new Dictionary<string, string> { ["filter"] = "true" });
            var marks = await Api.EdGetAsync("marks");
            _timetable = timetable; _marks = J.Objects(marks["marks"]).OrderByDescending(m => J.Date(m, "date_saisie") ?? J.Date(m, "date") ?? DateTime.MinValue).ToList();
        }
        catch (Exception ex) { _error.Message = "ÉcoleDirecte : " + ex.Message; _error.IsOpen = true; }
        finally { _loading = false; Render(); }
    }

    private void Render()
    {
        _content.Children.Clear();
        if (_loading) { _content.Children.Add(new ProgressRing { Width = 28, Height = 28, IsActive = true, HorizontalAlignment = HorizontalAlignment.Center }); return; }
        if (_section == 1) RenderPlanning(); else if (_section == 2) RenderNotes(); else RenderHome();
    }

    private void RenderHome()
    {
        var tomorrow = DateTime.Today.AddDays(1); var rows = CoursesOn(tomorrow);
        var stats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        Stat(stats, "Début demain", rows.FirstOrDefault() is { } first ? Time(first, "horaireDebut") : "—", rows.Count == 0 ? "Aucun cours" : "premier cours");
        Stat(stats, "Fin demain", rows.LastOrDefault() is { } last ? Time(last, "horaireFin") : "—", "dernier cours");
        Stat(stats, "Cours demain", $"{rows.Count}", $"{CourseHours(rows):0.0} h de cours");
        Stat(stats, "Dernière note", _marks.FirstOrDefault() is { } mark ? Grade(mark) : "—", _marks.FirstOrDefault() is { } m ? Subject(m) : "Aucune note");
        _content.Children.Add(stats);
        CardSection("Prochains changements", Cancelled.Concat(Modified).Take(6).ToList(), row => ChangeRow(row, Cancelled.Any(c => ReferenceEquals(c, row))));
        var notes = new StackPanel { Spacing = 6 }; if (_marks.Count == 0) notes.Children.Add(UiKit.EmptyState("Aucune note", "Les notes apparaîtront après une synchronisation.")); else foreach (var m in _marks.Take(6)) notes.Children.Add(MarkRow(m)); AddCard("Notes récentes", notes);
        var busy = Courses.GroupBy(c => J.Date(c, "date")?.ToString("dddd", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) ?? "Autre").OrderByDescending(g => g.Count()).Take(4).ToList();
        var busyPanel = new StackPanel { Spacing = 7 }; foreach (var group in busy) busyPanel.Children.Add(new TextBlock { Text = $"{char.ToUpper(group.Key[0])}{group.Key[1..]}  ·  {group.Count()} cours", Foreground = UiKit.PrimaryText }); AddCard("Jours les plus chargés", busyPanel);
    }

    private void RenderPlanning()
    {
        var navigation = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 0, 0, 4) };
        navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var previous = new Button { Content = "‹", Width = 38, Height = 38, IsEnabled = _weekOffset > 0 };
        previous.Click += (_, _) => { _weekOffset = Math.Max(0, _weekOffset - 1); Render(); };
        var next = new Button { Content = "›", Width = 38, Height = 38, IsEnabled = _weekOffset < 11 };
        next.Click += (_, _) => { _weekOffset = Math.Min(11, _weekOffset + 1); Render(); };
        navigation.Children.Add(previous);
        navigation.Children.Add(new TextBlock { Text = _weekOffset == 0 ? "Cette semaine" : $"Semaine +{_weekOffset}", FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
        Grid.SetColumn(next, 2); navigation.Children.Add(next); _content.Children.Add(navigation);
        _content.Children.Add(new TextBlock { Text = "Planning scolaire · trois prochains mois", FontSize = 12, Foreground = UiKit.SecondaryText });
        for (var i = 0; i < 7; i++)
        {
            var date = DateTime.Today.AddDays(_weekOffset * 7 + i); var rows = CoursesOn(date); var panel = new StackPanel { Spacing = 6 }; panel.Children.Add(new TextBlock { Text = J.FmtDayTitle(date), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
            if (rows.Count == 0) panel.Children.Add(new TextBlock { Text = "Pas de cours", Foreground = UiKit.SecondaryText }); else foreach (var row in rows) panel.Children.Add(CourseRow(row)); AddCard(null, panel);
        }
        CardSection("Cours annulés", Cancelled.Take(12).ToList(), row => ChangeRow(row, false)); CardSection("Cours modifiés", Modified.Take(12).ToList(), row => ChangeRow(row, true));
    }

    private void RenderNotes()
    {
        _content.Children.Add(new TextBlock { Text = "Toutes les notes", FontSize = 21, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        foreach (var group in _marks.GroupBy(Subject).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)) { var panel = new StackPanel { Spacing = 5 }; foreach (var row in group) panel.Children.Add(MarkRow(row)); AddCard(group.Key, panel); }
        if (_marks.Count == 0) _content.Children.Add(UiKit.EmptyState("Aucune note", "Les notes apparaîtront après une synchronisation."));
    }

    private void CardSection(string title, List<JsonObject> rows, Func<JsonObject, UIElement> renderer) { var panel = new StackPanel { Spacing = 5 }; if (rows.Count == 0) panel.Children.Add(new TextBlock { Text = title == "Cours annulés" ? "Aucun cours annulé." : "Aucun changement.", Foreground = UiKit.SecondaryText }); else foreach (var row in rows) panel.Children.Add(renderer(row)); AddCard(title, panel); }
    private void AddCard(string? title, UIElement child) { var panel = new StackPanel { Spacing = 10 }; if (!string.IsNullOrEmpty(title)) panel.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText }); panel.Children.Add(child); var card = UiKit.Card(16, 16); UiKit.SetCardContent(card, panel); _content.Children.Add(card); }
    private void Stat(StackPanel parent, string title, string value, string detail) { var card = UiKit.Card(13, 14); var panel = new StackPanel { Spacing = 4 }; panel.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 10, Foreground = UiKit.SecondaryText }); panel.Children.Add(new TextBlock { Text = value, FontSize = 21, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText }); panel.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = UiKit.SecondaryText }); UiKit.SetCardContent(card, panel); parent.Children.Add(card); }
    private UIElement ChangeRow(JsonObject row, bool modified) { var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(6) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.Children.Add(new TextBlock { Text = modified ? "↗" : "×", FontSize = 20, Foreground = modified ? new SolidColorBrush(Colors.Orange) : new SolidColorBrush(Colors.Red) }); var body = new StackPanel(); body.Children.Add(new TextBlock { Text = Subject(row), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText }); body.Children.Add(new TextBlock { Text = $"{J.Str(row, "date")} · {J.Str(row, "horaireDebut")}", FontSize = 11, Foreground = UiKit.SecondaryText }); Grid.SetColumn(body, 1); grid.Children.Add(body); return grid; }
    private UIElement CourseRow(JsonObject row) { var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(6) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.Children.Add(new TextBlock { Text = $"{J.Str(row, "horaireDebut")}–{J.Str(row, "horaireFin")}", Foreground = UiKit.Accent }); var text = new TextBlock { Text = Subject(row), Foreground = UiKit.PrimaryText, FontWeight = Microsoft.UI.Text.FontWeights.Medium }; Grid.SetColumn(text, 1); grid.Children.Add(text); return grid; }
    private UIElement MarkRow(JsonObject row) { var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(6) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); var body = new StackPanel(); body.Children.Add(new TextBlock { Text = J.Str(row, "titre").Length == 0 ? "Évaluation" : J.Str(row, "titre"), Foreground = UiKit.PrimaryText, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }); body.Children.Add(new TextBlock { Text = $"{Subject(row)} · {J.Str(row, "date")}", Foreground = UiKit.SecondaryText, FontSize = 11 }); grid.Children.Add(body); var score = new TextBlock { Text = Grade(row), Foreground = UiKit.Accent, FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 18, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(score, 1); grid.Children.Add(score); return grid; }
    private static string Grade(JsonObject row) { var value = J.Str(row, "note"); var max = J.Str(row, "note_sur"); return max.Length == 0 ? value : $"{value}/{max}"; }
    private static double CourseHours(IEnumerable<JsonObject> rows) => rows.Sum(row =>
    {
        static int? Minutes(string value)
        {
            var parts = value.Split(':');
            return parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m) ? h * 60 + m : null;
        }
        var start = Minutes(J.Str(row, "horaireDebut")); var end = Minutes(J.Str(row, "horaireFin"));
        return start.HasValue && end >= start ? (end!.Value - start.Value) / 60.0 : 0;
    });
}
