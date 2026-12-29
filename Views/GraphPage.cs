using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Storage.Pickers;
using Windows.System;
using Lumaris.Services;

namespace Lumaris.Views;

/// Grapheur de chapitre. Le calcul numérique se fait localement ; les
/// documents ne vont en D1 qu’après le clic explicite sur Enregistrer.
public sealed class GraphPage : LumarisPage
{
    public static int PendingSubjectId;
    private static readonly string[] Colors = { "#61E3FF", "#C0A1FF", "#FFC36F", "#67E8B3", "#FF87AC", "#A9BAFF", "#E2E980", "#FF9479" };
    private readonly ComboBox _subject = new() { Header = "Matière", MinWidth = 240 };
    private readonly ComboBox _saved = new() { Header = "Graphiques enregistrés", MinWidth = 280 };
    private readonly ComboBox _mode = new() { Header = "Série", MinWidth = 200 };
    private readonly TextBox _title = new() { Header = "Titre", Text = "Étude de fonction", MaxLength = 120 };
    private readonly TextBox _description = new() { Header = "Explications / méthode", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 68, MaxLength = 4000 };
    private readonly TextBox _expression = new() { Header = "f(x)", Text = "x^2-2", PlaceholderText = "ex. sin(x), 2x ou x^2-3x+1" };
    private readonly TextBox _manual = new() { Header = "Valeurs manuelles · x ; y par ligne", Text = "-2 ; 4\n-1 ; 1\n0 ; 0\n1 ; 1\n2 ; 4", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110, Visibility = Visibility.Collapsed };
    private readonly StackPanel _sequenceFields = new() { Orientation = Orientation.Horizontal, Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _sequenceStart = NumberBox("Rang n₀", "0");
    private readonly TextBox _sequenceEnd = NumberBox("Rang n₁", "12");
    private readonly TextBox _sequenceInitial = NumberBox("Terme initial uₙ₀", "3");
    private readonly TextBox _xmin = NumberBox("x min", "-6");
    private readonly TextBox _xmax = NumberBox("x max", "6");
    private readonly TextBox _ymin = NumberBox("y min", "-2");
    private readonly TextBox _ymax = NumberBox("y max", "8");
    private readonly TextBox _probe = NumberBox("Point x₀", "1");
    private readonly TextBox _from = NumberBox("Intégrale de", "0");
    private readonly TextBox _to = NumberBox("à", "2");
    private readonly CheckBox _derivative = new() { Content = "Tracer f′ (approx.)", IsChecked = true };
    private readonly CheckBox _tangent = new() { Content = "Tangente en x₀", IsChecked = true };
    private readonly CheckBox _primitive = new() { Content = "Tracer une primitive numérique", IsChecked = false };
    private readonly Canvas _canvas = new() { Width = 760, Height = 420 };
    private readonly TextBlock _analysis = new() { TextWrapping = TextWrapping.Wrap, Foreground = UiKit.PrimaryText, FontSize = 13 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText, FontSize = 12 };
    private readonly TextBlock _valueTable = new() { TextWrapping = TextWrapping.NoWrap, Foreground = UiKit.PrimaryText, FontSize = 12, FontFamily = new FontFamily("Consolas") };
    private readonly Expander _tableExpander = new() { Header = "Table de valeurs", IsExpanded = false };
    private readonly Button _saveButton = new() { Content = "Enregistrer dans la matière" };
    private readonly InfoBar _error;
    private List<JsonObject> _entries = new();
    private string? _graphId;
    private string? _revision;
    private bool _refreshing;
    private bool _dirty = true;
    private string _lastMode = "function";

    public GraphPage()
    {
        var root = new StackPanel { Padding = new Thickness(18, 12, 18, 22), Spacing = 12, MaxWidth = 1180 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = root };
        Content = scroll;
        root.Children.Add(new TextBlock { Text = "Laboratoire de graphiques", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        root.Children.Add(new TextBlock { Text = "Fonctions, étude locale, primitives numériques et valeurs saisies à la main. Les résultats marqués ≈ sont des approximations numériques.", FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });

        var library = UiKit.Card(13);
        var libraryRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        libraryRow.Children.Add(_subject); libraryRow.Children.Add(_saved); libraryRow.Children.Add(_saveButton);
        var fileMenu = new Button { Content = "Importer / exporter" };
        var flyout = new MenuFlyout();
        var import = new MenuFlyoutItem { Text = "Importer un graphique…" }; import.Click += async (_, _) => await ImportAsync();
        var export = new MenuFlyoutItem { Text = "Télécharger ce graphique…" }; export.Click += async (_, _) => await ExportAsync();
        var delete = new MenuFlyoutItem { Text = "Supprimer le graphique enregistré" }; delete.Click += async (_, _) => await DeleteAsync();
        flyout.Items.Add(import); flyout.Items.Add(export); flyout.Items.Add(delete); fileMenu.Flyout = flyout;
        libraryRow.Children.Add(fileMenu); UiKit.SetCardContent(library, libraryRow); root.Children.Add(library);
        _error = UiKit.ErrorBar(null); root.Children.Add(_error);

        var editor = UiKit.Card(14);
        var fields = new StackPanel { Spacing = 10 };
        fields.Children.Add(_title); fields.Children.Add(_description);
        _mode.Items.Add(new ComboBoxItem { Content = "Fonction f(x)", Tag = "function" });
        _mode.Items.Add(new ComboBoxItem { Content = "Suite explicite uₙ = f(n)", Tag = "explicit" });
        _mode.Items.Add(new ComboBoxItem { Content = "Suite récurrente uₙ₊₁ = f(n, uₙ)", Tag = "recurrence" });
        _mode.Items.Add(new ComboBoxItem { Content = "Valeurs manuelles", Tag = "points" });
        _mode.SelectedIndex = 0;
        _mode.SelectionChanged += (_, _) =>
        {
            var oldMode = _lastMode;
            UpdateMode();
            if (!_refreshing && oldMode != Mode && (Mode is "explicit" or "recurrence")) FitSequenceToData();
            Changed();
        };
        fields.Children.Add(_mode); fields.Children.Add(_expression); fields.Children.Add(_sequenceFields); fields.Children.Add(_manual);
        _sequenceFields.Children.Add(_sequenceStart); _sequenceFields.Children.Add(_sequenceEnd); _sequenceFields.Children.Add(_sequenceInitial);
        var bounds = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var box in new[] { _xmin, _xmax, _ymin, _ymax, _probe, _from, _to }) bounds.Children.Add(box);
        fields.Children.Add(bounds);
        var switches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        switches.Children.Add(_derivative); switches.Children.Add(_tangent); switches.Children.Add(_primitive); fields.Children.Add(switches);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var calculate = new Button { Content = "Tracer et analyser" }; calculate.Click += (_, _) => { _dirty = true; RenderGraph(); };
        var fresh = new Button { Content = "Nouveau brouillon" }; fresh.Click += (_, _) => NewDraft();
        actions.Children.Add(calculate); actions.Children.Add(fresh); fields.Children.Add(actions);
        UiKit.SetCardContent(editor, fields); root.Children.Add(editor);

        var plotCard = UiKit.Card(12, 16);
        var plot = new StackPanel { Spacing = 8 };
        plot.Children.Add(new Viewbox { Child = _canvas, Height = 420, Stretch = Stretch.Uniform });
        _analysis.Text = "f(1) = —"; plot.Children.Add(_analysis); plot.Children.Add(_status);
        UiKit.SetCardContent(plotCard, plot); root.Children.Add(plotCard);
        _tableExpander.Content = new ScrollViewer { Content = _valueTable, MaxHeight = 220, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(_tableExpander);

        foreach (var box in new[] { _title, _description, _expression, _manual, _sequenceStart, _sequenceEnd, _sequenceInitial, _xmin, _xmax, _ymin, _ymax, _probe, _from, _to })
            box.TextChanged += (_, _) => Changed();
        _derivative.Toggled += (_, _) => Changed(); _tangent.Toggled += (_, _) => Changed(); _primitive.Toggled += (_, _) => Changed();
        _saveButton.Click += async (_, _) => await SaveAsync();
        _subject.SelectionChanged += async (_, _) => { if (!_refreshing) await SubjectChangedAsync(); };
        _saved.SelectionChanged += (_, _) => { if (!_refreshing) OpenSelected(); };
        Store.Changed += (_, _) => DispatcherQueue.TryEnqueue(PopulateSubjects);
        Loaded += async (_, _) => { PopulateSubjects(); RenderGraph(); if (Store.Subjects.Count == 0) _ = Store.LoadAllAsync(); };
    }

    private static TextBox NumberBox(string title, string value) => new() { Header = title, Text = value, Width = 96 };

    private int SubjectId => (_subject.SelectedItem as ComboBoxItem)?.Tag is int id ? id : 0;
    private string Mode => (_mode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "function";

    private void PopulateSubjects()
    {
        if (_refreshing) return;
        var wanted = PendingSubjectId > 0 ? PendingSubjectId : SubjectId;
        _refreshing = true; _subject.Items.Clear();
        foreach (var item in Store.Subjects)
            _subject.Items.Add(new ComboBoxItem { Content = J.Str(item, "subject_name"), Tag = J.Int(item, "subject_id") });
        var match = Enumerable.Range(0, _subject.Items.Count).FirstOrDefault(i => (_subject.Items[i] as ComboBoxItem)?.Tag is int value && value == wanted, -1);
        if (match < 0 && _subject.Items.Count > 0) match = 0;
        _subject.SelectedIndex = match;
        PendingSubjectId = 0;
        _refreshing = false;
        _saveButton.IsEnabled = SubjectId > 0;
        if (SubjectId > 0) _ = SubjectChangedAsync();
    }

    private async Task SubjectChangedAsync(string? preferredGraphId = null)
    {
        var subjectId = SubjectId;
        _saveButton.IsEnabled = subjectId > 0;
        _entries.Clear(); _graphId = null; _revision = null;
        _refreshing = true; _saved.Items.Clear();
        _saved.Items.Add(new ComboBoxItem { Content = "Brouillon non enregistré", Tag = "" }); _saved.SelectedIndex = 0;
        _refreshing = false;
        if (subjectId == 0) { _status.Text = "Choisis une matière pour ouvrir ou enregistrer un graphique."; return; }
        try
        {
            var entries = await Api.SubjectGraphsAsync(subjectId);
            // A slower request from the previous selection must not replace
            // the list belonging to the currently selected subject.
            if (SubjectId != subjectId) return;
            _entries = entries;
            _refreshing = true; _saved.Items.Clear(); _saved.Items.Add(new ComboBoxItem { Content = "Brouillon non enregistré", Tag = "" });
            foreach (var entry in _entries)
                _saved.Items.Add(new ComboBoxItem { Content = J.Str(J.Dict(entry["document"]), "title"), Tag = J.Str(entry, "id") });
            var selected = preferredGraphId == null ? -1 : Enumerable.Range(1, Math.Max(0, _saved.Items.Count - 1))
                .FirstOrDefault(i => (_saved.Items[i] as ComboBoxItem)?.Tag?.ToString() == preferredGraphId, -1);
            _saved.SelectedIndex = selected >= 0 ? selected : 0;
            _refreshing = false;
            if (selected >= 0) OpenSelected();
            else _status.Text = $"{_entries.Count} graphique{(_entries.Count == 1 ? "" : "s")} enregistré{(_entries.Count == 1 ? "" : "s")} dans cette matière.";
        }
        catch (Exception ex) { _refreshing = false; _status.Text = "Liste indisponible : " + ex.Message; }
    }

    private void OpenSelected()
    {
        var id = (_saved.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (string.IsNullOrEmpty(id)) { _graphId = null; _revision = null; _dirty = true; _status.Text = "Brouillon · rien n’est encore enregistré."; return; }
        var entry = _entries.FirstOrDefault(e => J.Str(e, "id") == id);
        if (entry == null) return;
        ApplyDocument(J.Dict(entry["document"])); _graphId = id; _revision = J.Str(entry, "revision"); _dirty = false;
        _status.Text = "Ouvert depuis « " + SelectedSubjectName() + " ».";
    }

    private void ApplyDocument(JsonObject doc)
    {
        _refreshing = true;
        _title.Text = J.Str(doc, "title"); _description.Text = J.Str(doc, "description");
        _xmin.Text = J.Str(doc, "xmin"); _xmax.Text = J.Str(doc, "xmax"); _ymin.Text = J.Str(doc, "ymin"); _ymax.Text = J.Str(doc, "ymax");
        _probe.Text = J.Str(doc, "probe"); _from.Text = J.Str(doc, "from"); _to.Text = J.Str(doc, "to");
        var series = J.Objects(doc["series"]).FirstOrDefault();
        var kind = J.Str(series, "kind");
        _mode.SelectedIndex = kind switch { "explicit" => 1, "recurrence" => 2, "points" => 3, _ => 0 };
        if (kind is "explicit" or "recurrence")
        {
            _expression.Text = J.Str(series, "expr");
            _sequenceStart.Text = J.Str(series, "start"); _sequenceEnd.Text = J.Str(series, "end");
            _sequenceInitial.Text = J.Str(series, "initial");
        }
        else if (kind == "points")
            _manual.Text = string.Join("\n", J.AsArray(series!["points"]).Select(point => point is JsonArray pair && pair.Count >= 2 ? $"{pair[0]} ; {pair[1]}" : ""));
        else _expression.Text = J.Str(series, "expr");
        _derivative.IsChecked = J.Bool(doc, "derivative"); _tangent.IsChecked = J.Bool(doc, "tangent");
        _primitive.IsChecked = J.Bool(doc, "primitive");
        _refreshing = false; UpdateMode(); RenderGraph();
    }

    private void UpdateMode()
    {
        var mode = Mode;
        if (!_refreshing && mode != _lastMode)
        {
            if (mode == "explicit" && _expression.Text == "x^2-2") _expression.Text = "n^2-3n+1";
            else if (mode == "recurrence" && (_expression.Text is "x^2-2" or "n^2-3n+1")) _expression.Text = "(u+2/u)/2";
            else if (mode == "function" && (_expression.Text is "n^2-3n+1" or "(u+2/u)/2")) _expression.Text = "x^2-2";
        }
        _lastMode = mode;
        _expression.Header = mode switch { "explicit" => "uₙ = f(n)", "recurrence" => "uₙ₊₁ = f(n, uₙ)", _ => "f(x)" };
        _expression.PlaceholderText = mode == "recurrence" ? "ex. (u+2/u)/2" : mode == "explicit" ? "ex. n^2-3n+1 ou 2^n" : "ex. sin(x), 2x ou x^2-3x+1";
        _expression.Visibility = Mode == "function" ? Visibility.Visible : Visibility.Collapsed;
        _manual.Visibility = Mode == "points" ? Visibility.Visible : Visibility.Collapsed;
        _sequenceFields.Visibility = Mode is "explicit" or "recurrence" ? Visibility.Visible : Visibility.Collapsed;
        _sequenceInitial.Visibility = Mode == "recurrence" ? Visibility.Visible : Visibility.Collapsed;
        _derivative.Visibility = Mode == "function" ? Visibility.Visible : Visibility.Collapsed;
        _tangent.Visibility = Mode == "function" ? Visibility.Visible : Visibility.Collapsed;
        _primitive.Visibility = Mode == "function" ? Visibility.Visible : Visibility.Collapsed;
        _tableExpander.Visibility = Mode == "function" ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Changed()
    {
        if (_refreshing) return;
        _dirty = true;
        _status.Text = "Brouillon local · enregistre-le explicitement pour le conserver dans la matière.";
        RenderGraph();
    }

    private bool TryNumber(TextBox field, out double value) => double.TryParse(field.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private List<(double X, double Y)> ReadPoints()
    {
        var result = new List<(double, double)>();
        var rows = _manual.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rows.Length is < 1 or > 1000) throw new InvalidOperationException("Saisis entre 1 et 1 000 paires x ; y.");
        for (var i = 0; i < rows.Length; i++)
        {
            var split = rows[i].Contains(';') ? rows[i].Split(';') : rows[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (split.Length != 2 || !double.TryParse(split[0].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.TryParse(split[1].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || Math.Abs(x) > 1e9 || Math.Abs(y) > 1e9)
                throw new InvalidOperationException($"Ligne {i + 1} : saisis x ; y avec un point-virgule entre les valeurs.");
            result.Add((x, y));
        }
        return result.OrderBy(p => p.Item1).ToList();
    }

    private void RenderGraph()
    {
        _canvas.Children.Clear();
        if (!TryNumber(_xmin, out var xmin) || !TryNumber(_xmax, out var xmax) || !TryNumber(_ymin, out var ymin) || !TryNumber(_ymax, out var ymax) || xmax <= xmin || ymax <= ymin)
        { _analysis.Text = "Les bornes min/max doivent être des nombres et min doit être inférieur à max."; return; }
        const double width = 760, height = 420, left = 48, right = 18, top = 18, bottom = 34;
        var plotW = width - left - right; var plotH = height - top - bottom;
        Point Map(double x, double y) => new(left + (x - xmin) / (xmax - xmin) * plotW, top + (ymax - y) / (ymax - ymin) * plotH);
        for (var i = 0; i <= 10; i++)
        {
            var gx = left + plotW * i / 10; var gy = top + plotH * i / 10;
            AddLine(gx, top, gx, top + plotH, Color.FromArgb(0x24, 0xD5, 0xE2, 0xF5));
            AddLine(left, gy, left + plotW, gy, Color.FromArgb(0x24, 0xD5, 0xE2, 0xF5));
        }
        if (xmin <= 0 && xmax >= 0) { var p = Map(0, ymin); AddLine(p.X, top, p.X, top + plotH, Color.FromArgb(0x99, 0xD5, 0xE2, 0xF5)); }
        if (ymin <= 0 && ymax >= 0) { var p = Map(xmin, 0); AddLine(left, p.Y, left + plotW, p.Y, Color.FromArgb(0x99, 0xD5, 0xE2, 0xF5)); }

        try
        {
            if (Mode == "function")
            {
                var segments = new List<Polyline>(); var line = new Polyline { Stroke = new SolidColorBrush(J.Hex(Colors[0]) ?? Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 2.5 };
                for (var i = 0; i <= 800; i++)
                {
                    var x = xmin + (xmax - xmin) * i / 800.0;
                    if (FunctionEvaluator.TryEvaluate(_expression.Text, x, out var y, out _) && y >= ymin - (ymax - ymin) * 2 && y <= ymax + (ymax - ymin) * 2)
                        line.Points.Add(Map(x, y));
                    else if (line.Points.Count > 1) { segments.Add(line); line = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 2.5 }; }
                    else line.Points.Clear();
                }
                if (line.Points.Count > 1) segments.Add(line);
                foreach (var segment in segments) _canvas.Children.Add(segment);
                if (_primitive.IsChecked == true)
                {
                    var primitive = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x72, 0xED, 0xB5)), StrokeThickness = 1.8 };
                    for (var i = 0; i <= 160; i++)
                    {
                        var x = xmin + (xmax - xmin) * i / 160.0;
                        if (TryIntegrate(value => FunctionEvaluator.TryEvaluate(_expression.Text, value, out var y, out _) ? y : double.NaN, from: 0, to: x, out var y))
                            primitive.Points.Add(Map(x, y));
                        else if (primitive.Points.Count > 1)
                        { _canvas.Children.Add(primitive); primitive = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x72, 0xED, 0xB5)), StrokeThickness = 1.8 }; }
                    }
                    if (primitive.Points.Count > 1) _canvas.Children.Add(primitive);
                }
                if (_derivative.IsChecked == true)
                {
                    var derivativeLine = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xFF, 0xBF, 0x75)), StrokeThickness = 1.7 };
                    var samples = 0;
                    for (var i = 0; i <= 400; i++)
                    {
                        var x = xmin + (xmax - xmin) * i / 400.0; var h = Math.Max(1, Math.Abs(x)) * 0.0002;
                        if (FunctionEvaluator.TryEvaluate(_expression.Text, x - h, out var a, out _) && FunctionEvaluator.TryEvaluate(_expression.Text, x + h, out var b, out _))
                        {
                            var y = (b - a) / (2 * h);
                            if (double.IsFinite(y) && y >= ymin - (ymax - ymin) * 2 && y <= ymax + (ymax - ymin) * 2) { derivativeLine.Points.Add(Map(x, y)); samples++; }
                        }
                    }
                    if (samples > 1) _canvas.Children.Add(derivativeLine);
                }
                _analysis.Text = AnalyseFunction(xmin, xmax, Map);
            }
            else if (Mode == "points")
            {
                var points = ReadPoints();
                _valueTable.Text = "x\ty\n" + string.Join("\n", points.Take(200).Select(point => $"{point.X:G8}\t{point.Y:G8}")) + (points.Count > 200 ? $"\n… {points.Count - 200} autres points" : "");
                var line = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 2.5 };
                foreach (var (x, y) in points)
                {
                    if (x < xmin || x > xmax || y < ymin || y > ymax)
                    {
                        if (line.Points.Count > 1) _canvas.Children.Add(line);
                        line = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 2.5 };
                        continue;
                    }
                    var p = Map(x, y); var dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)) };
                    Canvas.SetLeft(dot, p.X - 3.5); Canvas.SetTop(dot, p.Y - 3.5); _canvas.Children.Add(dot); line.Points.Add(p);
                }
                if (line.Points.Count > 1) _canvas.Children.Add(line);
                _analysis.Text = $"{points.Count} points saisis · triés par abscisse. Les valeurs hors fenêtre restent dans le document.";
            }
            else
            {
                var (points, start, end) = ReadSequence();
                _valueTable.Text = "n\tuₙ\tΣ uₖ\n" + string.Join("\n", points.Take(200).Select((point, index) => $"{point.X:G0}\t{point.Y:G8}\t{points.Take(index + 1).Where(value => double.IsFinite(value.Y)).Sum(value => value.Y):G8}")) + (points.Count > 200 ? $"\n… {points.Count - 200} autres termes" : "");
                var line = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 1.8 };
                var visible = 0;
                foreach (var (n, value) in points)
                {
                    if (!double.IsFinite(value) || n < xmin || n > xmax || value < ymin || value > ymax)
                    {
                        if (line.Points.Count > 1) _canvas.Children.Add(line);
                        line = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0x61, 0xE3, 0xFF)), StrokeThickness = 1.8 };
                        continue;
                    }
                    var p = Map(n, value);
                    line.Points.Add(p);
                    var dot = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xB9, 0x7C, 0xFF)) };
                    Canvas.SetLeft(dot, p.X - 4); Canvas.SetTop(dot, p.Y - 4); _canvas.Children.Add(dot); visible++;
                }
                if (line.Points.Count > 1) _canvas.Children.Add(line);
                _analysis.Text = AnalyseSequence(points, start, end, visible);
            }
            AddText($"{xmin:G4}", left - 12, top + plotH + 8); AddText($"{xmax:G4}", left + plotW - 25, top + plotH + 8);
            AddText($"{ymax:G4}", 3, top - 4); AddText($"{ymin:G4}", 3, top + plotH - 12);
        }
        catch (Exception ex) { _analysis.Text = ex.Message; }
    }

    private (List<(double X, double Y)> Points, int Start, int End) ReadSequence()
    {
        if (!TryNumber(_sequenceStart, out var rawStart) || !TryNumber(_sequenceEnd, out var rawEnd) ||
            rawStart < 0 || rawEnd < rawStart || rawEnd > 2000 || rawStart != Math.Round(rawStart) || rawEnd != Math.Round(rawEnd))
            throw new InvalidOperationException("Les rangs doivent être des entiers compris entre 0 et 2 000, avec n₀ ≤ n₁.");
        var start = (int)rawStart; var end = (int)rawEnd;
        var points = new List<(double, double)>(end - start + 1);
        var previous = 0.0;
        if (Mode == "recurrence" && !TryNumber(_sequenceInitial, out previous))
            throw new InvalidOperationException("Saisis le terme initial u₀.");
        for (var n = start; n <= end; n++)
        {
            double value;
            if (Mode == "explicit")
            {
                if (!FunctionEvaluator.TryEvaluate(_expression.Text, n, double.NaN, out value, out var error))
                    value = double.NaN;
            }
            else
            {
                value = previous;
                if (n < end && FunctionEvaluator.TryEvaluate(_expression.Text, n, previous, out var next, out _)) previous = next;
                else if (n < end) previous = double.NaN;
            }
            points.Add((n, value));
        }
        return (points, start, end);
    }

    private string AnalyseSequence(List<(double X, double Y)> points, int start, int end, int visible)
    {
        var defined = points.Where(point => double.IsFinite(point.Y)).ToList();
        var terms = defined.Take(24).Select(point => $"u{point.X:G0}={point.Y:G6}");
        var sum = defined.Sum(point => point.Y);
        var differences = defined.Zip(defined.Skip(1), (left, right) => right.Y - left.Y).ToArray();
        var variation = differences.Length == 0 ? "variation non déterminée" :
            differences.All(value => value >= -1e-10) ? "croissante sur les rangs définis" :
            differences.All(value => value <= 1e-10) ? "décroissante sur les rangs définis" : "non monotone sur ces rangs";
        var label = Mode == "explicit" ? "Suite explicite" : "Suite récurrente";
        return $"{label} · rangs {start} à {end}\n{defined.Count}/{points.Count} termes définis · {visible} visibles\nΣ uₙ ≈ {sum:G8} · {variation}\n{string.Join("  ·  ", terms)}";
    }

    private void FitSequenceToData()
    {
        try
        {
            var (points, start, end) = ReadSequence();
            var defined = points.Where(point => double.IsFinite(point.Y)).ToArray();
            if (defined.Length == 0) return;
            var low = defined.Min(point => point.Y); var high = defined.Max(point => point.Y);
            var pad = Math.Max(0.5, (high - low) * 0.08);
            _xmin.Text = (start - 0.5).ToString("G8", CultureInfo.InvariantCulture);
            _xmax.Text = (end + 0.5).ToString("G8", CultureInfo.InvariantCulture);
            _ymin.Text = (low - pad).ToString("G8", CultureInfo.InvariantCulture);
            _ymax.Text = (high + pad).ToString("G8", CultureInfo.InvariantCulture);
        }
        catch { /* The editor below will display the useful input error. */ }
    }

    private string AnalyseFunction(double xmin, double xmax, Func<double, double, Point> map)
    {
        if (!TryNumber(_probe, out var x0)) x0 = 0;
        if (!TryNumber(_from, out var from)) from = 0;
        if (!TryNumber(_to, out var to)) to = 1;
        bool F(double x, out double y) => FunctionEvaluator.TryEvaluate(_expression.Text, x, out y, out _);
        var lines = new List<string>();
        if (F(x0, out var y0)) lines.Add($"f({x0:G5}) ≈ {y0:G7}"); else lines.Add($"f({x0:G5}) n’est pas définie.");
        if (_primitive.IsChecked == true)
            lines.Add(TryIntegrate(FiniteFunction, 0, x0, out var primitiveAtX) ? $"F({x0:G5}) ≈ {primitiveAtX:G7} · primitive numérique avec F(0)=0" : "F(x₀) indisponible sur cet intervalle.");
        const double h = 0.0001;
        if (F(x0 - 2 * h, out var fm2) && F(x0 - h, out var fm1) && F(x0 + h, out var fp1) && F(x0 + 2 * h, out var fp2))
        {
            var slope = (fm2 - 8 * fm1 + 8 * fp1 - fp2) / (12 * h);
            lines.Add($"f′({x0:G5}) ≈ {slope:G7} · dérivée numérique");
            if (_tangent.IsChecked == true && F(x0, out y0))
            {
                var tangent = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xFF, 0xEC, 0x92)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 } };
                tangent.Points.Add(map(xmin, y0 + slope * (xmin - x0)));
                tangent.Points.Add(map(xmax, y0 + slope * (xmax - x0)));
                _canvas.Children.Add(tangent);
            }
        }
        if (to != from)
        {
            var lo = Math.Min(from, to); var hi = Math.Max(from, to);
            const int n = 400; var step = (hi - lo) / n; var sum = 0.0; var valid = true;
            for (var i = 0; i <= n; i++)
            {
                if (!F(lo + i * step, out var y)) { valid = false; break; }
                sum += (i == 0 || i == n ? 1 : i % 2 == 0 ? 2 : 4) * y;
            }
            var signed = Math.Sign(to - from) * sum * step / 3;
            lines.Add(valid ? $"∫[{from:G4}; {to:G4}] f(x) dx ≈ {signed:G7} · Simpson" : "Intégrale non calculée : discontinuité ou valeur non définie.");
        }
        var roots = new List<double>(); var last = double.NaN; var lastX = xmin;
        for (var i = 0; i <= 500; i++)
        {
            var x = xmin + (xmax - xmin) * i / 500.0;
            if (!F(x, out var y)) { last = double.NaN; lastX = x; continue; }
            if (double.IsFinite(last) && last * y < 0)
            {
                var a = lastX; var b = x; var fa = last;
                for (var j = 0; j < 42; j++) { var m = (a + b) / 2; if (!F(m, out var fm)) break; if (fa * fm <= 0) b = m; else { a = m; fa = fm; } }
                roots.Add((a + b) / 2);
            }
            if (Math.Abs(y) < 1e-7) roots.Add(x);
            last = y; lastX = x;
        }
        lines.Add(roots.Count == 0 ? "Zéros détectés dans la fenêtre : aucun (numérique)." : "Zéros détectés ≈ " + string.Join(" · ", roots.DistinctBy(v => Math.Round(v, 4)).Take(12).Select(v => v.ToString("G5", CultureInfo.InvariantCulture))));
        return string.Join("\n", lines);

        bool FiniteFunction(double value) => F(value, out var output) ? output : double.NaN;
    }

    private static bool TryIntegrate(Func<double, double> function, double from, double to, out double result)
    {
        result = double.NaN;
        if (from == to) { result = 0; return true; }
        if (!double.IsFinite(from) || !double.IsFinite(to) || Math.Abs(to - from) > 1e6) return false;
        var sign = Math.Sign(to - from); var lo = Math.Min(from, to); var hi = Math.Max(from, to);
        const int n = 200; var step = (hi - lo) / n; var sum = 0.0;
        for (var i = 0; i <= n; i++)
        {
            var y = function(lo + i * step);
            if (!double.IsFinite(y)) return false;
            sum += (i == 0 || i == n ? 1 : i % 2 == 0 ? 2 : 4) * y;
        }
        result = sign * sum * step / 3;
        return double.IsFinite(result);
    }

    private void AddLine(double x1, double y1, double x2, double y2, Microsoft.UI.Color color)
    {
        _canvas.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = new SolidColorBrush(color), StrokeThickness = 1 });
    }

    private void AddText(string text, double x, double y)
    {
        var label = new TextBlock { Text = text, FontSize = 10, Foreground = UiKit.SecondaryText };
        Canvas.SetLeft(label, x); Canvas.SetTop(label, y); _canvas.Children.Add(label);
    }

    private JsonObject BuildDocument()
    {
        if (!TryNumber(_xmin, out var xmin) || !TryNumber(_xmax, out var xmax) || !TryNumber(_ymin, out var ymin) || !TryNumber(_ymax, out var ymax) || !TryNumber(_probe, out var probe) || !TryNumber(_from, out var from) || !TryNumber(_to, out var to) || xmax <= xmin || ymax <= ymin)
            throw new InvalidOperationException("Vérifie les bornes, le point x₀ et l’intervalle d’intégration.");
        var series = new JsonObject { ["name"] = Mode switch { "function" => "f", "explicit" => "Suite explicite", "recurrence" => "Suite récurrente", _ => "Valeurs mesurées" }, ["color"] = "#61e3ff", ["visible"] = true };
        if (Mode == "function") { series["kind"] = "function"; series["expr"] = _expression.Text.Trim(); }
        else if (Mode is "explicit" or "recurrence")
        {
            var (points, start, end) = ReadSequence();
            series["kind"] = Mode; series["expr"] = _expression.Text.Trim(); series["start"] = start; series["end"] = end;
            if (Mode == "recurrence") series["initial"] = points[0].Y;
        }
        else
        {
            series["kind"] = "points"; series["mode"] = "line"; series["fit"] = "none";
            var values = new JsonArray(); foreach (var (x, y) in ReadPoints()) values.Add(new JsonArray(JsonValue.Create(x), JsonValue.Create(y)));
            series["points"] = values;
        }
        return new JsonObject
        {
            ["version"] = 1, ["title"] = _title.Text.Trim(), ["description"] = _description.Text,
            ["xLabel"] = "x", ["yLabel"] = "f(x)", ["xmin"] = xmin, ["xmax"] = xmax, ["ymin"] = ymin, ["ymax"] = ymax,
            ["a"] = 1, ["b"] = 0, ["c"] = 0, ["probe"] = probe, ["probe2"] = probe, ["from"] = from, ["to"] = to,
            ["grid"] = true, ["axes"] = true, ["series"] = new JsonArray(series), ["active"] = 0,
            ["derivative"] = Mode == "function" && _derivative.IsChecked == true, ["second"] = false, ["primitive"] = Mode == "function" && _primitive.IsChecked == true, ["area"] = false,
            ["tangent"] = Mode == "function" && _tangent.IsChecked == true, ["secant"] = false, ["limits"] = false, ["roots"] = true,
            ["extrema"] = false, ["inflections"] = false, ["variation"] = false, ["crossings"] = false, ["join"] = false, ["cobweb"] = false,
        };
    }

    private async Task SaveAsync()
    {
        if (SubjectId <= 0) { _status.Text = "Choisis une matière avant d’enregistrer."; return; }
        if (string.IsNullOrWhiteSpace(_title.Text)) { _status.Text = "Ajoute un titre au graphique."; return; }
        var subjectId = SubjectId;
        var subjectName = SelectedSubjectName();
        _saveButton.IsEnabled = false; _error.IsOpen = false;
        try
        {
            var result = await Api.SubjectGraphSaveAsync(subjectId, _graphId, _revision, BuildDocument());
            var savedId = J.Str(result, "id");
            _dirty = false;
            if (SubjectId == subjectId)
            {
                await SubjectChangedAsync(savedId);
                _status.Text = $"Graphique enregistré dans « {subjectName} ».";
            }
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        finally { _saveButton.IsEnabled = SubjectId > 0; }
    }

    private async Task DeleteAsync()
    {
        if (SubjectId <= 0 || string.IsNullOrEmpty(_graphId) || string.IsNullOrEmpty(_revision)) return;
        var dialog = new ContentDialog { Title = "Supprimer ce graphique ?", Content = _title.Text, PrimaryButtonText = "Supprimer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try { await Api.SubjectGraphDeleteAsync(SubjectId, _graphId, _revision); _graphId = null; _revision = null; NewDraft(); await SubjectChangedAsync(); }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private void NewDraft()
    {
        _refreshing = true; _title.Text = "Étude de fonction"; _description.Text = ""; _expression.Text = "x^2-2"; _manual.Text = "-2 ; 4\n-1 ; 1\n0 ; 0\n1 ; 1\n2 ; 4";
        _sequenceStart.Text = "0"; _sequenceEnd.Text = "12"; _sequenceInitial.Text = "3";
        _mode.SelectedIndex = 0; _xmin.Text = "-6"; _xmax.Text = "6"; _ymin.Text = "-2"; _ymax.Text = "8"; _probe.Text = "1"; _from.Text = "0"; _to.Text = "2";
        _derivative.IsChecked = true; _tangent.IsChecked = true; _primitive.IsChecked = false; _graphId = null; _revision = null; _dirty = true;
        _refreshing = false; UpdateMode(); RenderGraph(); _status.Text = "Brouillon local · rien n’est encore enregistré.";
        _refreshing = true; if (_saved.Items.Count > 0) _saved.SelectedIndex = 0; _refreshing = false;
    }

    private async Task ExportAsync()
    {
        try
        {
            var picker = new FileSavePicker(); picker.FileTypeChoices.Add("Graphique Lumaris", new List<string> { ".lumaris-graph.json" }); picker.SuggestedFileName = (_title.Text.Length > 0 ? _title.Text : "graphique").Replace(' ', '-');
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!));
            var file = await picker.PickSaveFileAsync(); if (file == null) return;
            var payload = new JsonObject { ["format"] = "lumaris-graph", ["version"] = 1, ["subject"] = SelectedSubjectName(), ["exportedAt"] = DateTimeOffset.UtcNow.ToString("o"), ["document"] = BuildDocument() };
            await Windows.Storage.FileIO.WriteTextAsync(file, payload.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            _status.Text = "Fichier graphique exporté.";
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private async Task ImportAsync()
    {
        try
        {
            var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!));
            var file = await picker.PickSingleFileAsync(); if (file == null) return;
            if (new FileInfo(file.Path).Length > 100 * 1024) throw new InvalidOperationException("Le fichier importé est limité à 100 Kio.");
            var payload = JsonNode.Parse(await Windows.Storage.FileIO.ReadTextAsync(file)) as JsonObject;
            if (J.Str(payload, "format") != "lumaris-graph" || J.Int(payload, "version") != 1) throw new InvalidOperationException("Fichier de graphique Lumaris non reconnu.");
            ApplyDocument(J.Dict(payload?["document"])); _graphId = null; _revision = null; _dirty = true;
            _status.Text = "Graphique importé en brouillon. Clique sur Enregistrer pour le conserver dans la matière.";
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private string SelectedSubjectName() => (_subject.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "matière";
}
