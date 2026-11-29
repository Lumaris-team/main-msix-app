using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Planning — miroir de TimetableView.swift : GET /api/ed/timetable?filter=true,
/// semaine A/B → jours → cartes cours, questionnaire QCM 2FA si demandé.
public sealed class TimetablePage : LumarisPage
{
    private static readonly string[] Days = { "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };
    private static readonly string[] DayLabels = { "Lun", "Mar", "Mer", "Jeu", "Ven", "Sam" };
    private static readonly string[] WeekKeys = { "semaineA", "semaineB" };
    private static readonly string[] WeekLabels = { "Cette semaine", "Semaine prochaine" };

    private JsonObject? _data;
    private int _week;
    private int _dayIndex = -1;
    private bool _loading;
    private string? _error;

    private readonly StackPanel _root;
    private readonly StackPanel _dayChips;
    private readonly StackPanel _courses;
    private readonly InfoBar _errorBar;
    private readonly ProgressRing _ring;

    public TimetablePage()
    {
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        scroll.Content = _root;
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Emploi du temps", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        var refresh = new Button { Content = "↻", FontSize = 16, Width = 40, Height = 40, Padding = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Foreground = UiKit.SecondaryText };
        refresh.Click += async (_, _) => await LoadAsync();
        Grid.SetColumn(refresh, 1); header.Children.Add(refresh);
        _root.Children.Add(header);

        // Semaine
        var weekRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _root.Children.Add(weekRow);
        var weekPicker = UiKit.PillPicker(WeekLabels, _week, i => { _week = i; RebuildDays(); RebuildCourses(); });
        weekRow.Children.Add(weekPicker);

        // Jours
        _dayChips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _root.Children.Add(_dayChips);

        _errorBar = UiKit.ErrorBar(null); _root.Children.Add(_errorBar);

        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Visibility = Visibility.Collapsed };
        _ring = new ProgressRing { Width = 20, Height = 20, IsActive = true };
        var statusText = new TextBlock { Text = "Connexion à ÉcoleDirecte…", FontSize = 13, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center };
        statusRow.Children.Add(_ring); statusRow.Children.Add(statusText);
        statusRow.Tag = statusText;
        _root.Children.Add(statusRow);
        _statusRow = statusRow;

        _courses = new StackPanel { Spacing = 8 };
        _root.Children.Add(_courses);

        RebuildDays();
        RebuildCourses();
        Loaded += async (_, _) => { if (_data == null) await LoadAsync(); };
    }

    private StackPanel? _statusRow;

    private int SelectedDay
    {
        get
        {
            if (_dayIndex >= 0 && _dayIndex < Days.Length) return _dayIndex;
            if (_week == 0)
            {
                // Aujourd'hui → index lun=0..sam=5
                var wd = (int)DateTime.Now.DayOfWeek; // Sunday=0
                var map = new Dictionary<int, int> { [1] = 0, [2] = 1, [3] = 2, [4] = 3, [5] = 4, [6] = 5 };
                return map.TryGetValue(wd, out var i) ? i : 0;
            }
            return 0;
        }
    }

    private JsonObject? WeekData =>
        _data?[WeekKeys[_week]] as JsonObject;

    private List<JsonObject> Courses()
    {
        var wd = WeekData;
        if (wd == null) return new List<JsonObject>();
        return J.Objects(wd[Days[SelectedDay]])
            .OrderBy(c => J.Str(c, "horaireDebut"), StringComparer.Ordinal)
            .ToList();
    }

    private void RebuildDays()
    {
        _dayChips.Children.Clear();
        for (var i = 0; i < Days.Length; i++)
        {
            var idx = i;
            var sel = i == SelectedDay;
            var btn = new Button
            {
                Content = DayLabels[i],
                Padding = new Thickness(16, 8, 16, 8),
                CornerRadius = new CornerRadius(16),
                Background = sel ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = sel ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            btn.Click += (_, _) => { _dayIndex = idx; RebuildDays(); RebuildCourses(); };
            _dayChips.Children.Add(btn);
        }
    }

    private void RebuildCourses()
    {
        _courses.Children.Clear();
        if (_loading) return;
        if (_error != null)
        {
            _courses.Children.Add(UiKit.EmptyState("ÉcoleDirecte indisponible", _error));
            return;
        }
        var courses = Courses();
        if (courses.Count == 0 && _data != null)
        {
            _courses.Children.Add(UiKit.EmptyState("Aucun cours", "Pas de cours ce jour-là."));
            return;
        }
        foreach (var c in courses)
        {
            var cancelled = J.Bool(c, "isAnnule");
            var card = UiKit.Card(12);
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var body = new StackPanel { Spacing = 3 };
            body.Children.Add(new TextBlock
            {
                Text = $"{J.Str(c, "horaireDebut")} – {J.Str(c, "horaireFin")}",
                FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.Accent,
            });
            var name = J.Str(c, "matiereEnseignee") is { Length: > 0 } mn ? mn : J.Str(c, "libelle");
            body.Children.Add(new TextBlock { Text = name, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText });
            if (J.Str(c, "enseignant") is { Length: > 0 } ens)
                body.Children.Add(new TextBlock { Text = ens, FontSize = 12, Foreground = UiKit.SecondaryText });
            if (J.Str(c, "salle") is { Length: > 0 } salle)
                body.Children.Add(new TextBlock { Text = $"📍 {salle}", FontSize = 11, Foreground = UiKit.SecondaryText });
            if (cancelled)
                body.Children.Add(new TextBlock { Text = "Annulé", FontSize = 11, Foreground = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xEF, 0x53, 0x50)) });
            Grid.SetColumn(body, 0); grid.Children.Add(body);
            UiKit.SetCardContent(card, grid);
            card.Opacity = cancelled ? 0.5 : 1.0;
            _courses.Children.Add(card);
        }
    }

    private async Task LoadAsync()
    {
        _loading = true; _error = null;
        _errorBar.IsOpen = false;
        if (_statusRow != null) _statusRow.Visibility = Visibility.Visible;
        RebuildCourses();
        try
        {
            var resp = await Api.EdGetAsync("timetable", new Dictionary<string, string> { ["filter"] = "true" });
            if (J.Bool(resp, "qcm_required"))
            {
                var props = J.AsArray(resp["propositions"]).Select(n => n?.ToString().Trim('"') ?? "").ToList();
                await ShowQcmAsync(J.Str(resp, "question"), props);
                _data = null;
                return;
            }
            if (resp["timetable"] is JsonObject tt && (tt["json"] != null || J.Bool(tt, "ok") == false))
                throw new ApiClient.APIError(J.Str(resp, "error"));
            _data = resp;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _errorBar.IsOpen = true; _errorBar.Message = ex.Message;
        }
        finally
        {
            _loading = false;
            if (_statusRow != null) _statusRow.Visibility = Visibility.Collapsed;
            RebuildDays(); RebuildCourses();
        }
    }

    private async Task ShowQcmAsync(string question, List<string> propositions)
    {
        var dlg = new ContentDialog
        {
            Title = "Vérification", PrimaryButtonText = "", CloseButtonText = "Plus tard",
            XamlRoot = XamlRoot,
        };
        var root = new StackPanel { Spacing = 12, MinWidth = 420 };
        root.Children.Add(new TextBlock { Text = "ÉcoleDirecte demande une vérification.", FontSize = 12, Foreground = UiKit.SecondaryText });
        root.Children.Add(new TextBlock { Text = question, FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        for (var i = 0; i < propositions.Count; i++)
        {
            var idx = i;
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 10, 14, 10),
                Content = $"{(char)('A' + i)})  {propositions[i]}",
            };
            btn.Click += async (_, _) =>
            {
                dlg.Hide();
                try { await Api.EdPostAsync("qcm", new JsonObject { ["choice"] = idx }); await LoadAsync(); }
                catch (Exception ex) { _error = ex.Message; _errorBar.IsOpen = true; _errorBar.Message = ex.Message; RebuildCourses(); }
            };
            root.Children.Add(btn);
        }
        dlg.Content = root;
        await dlg.ShowAsync();
    }
}
