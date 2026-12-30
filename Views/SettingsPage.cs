using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Réglages — miroir de SettingsView.swift : personnalisation du fond
/// (dégradé linéaire/radial/diffus ou uni, 3 couleurs, orientation) + typographie,
/// aperçu live via ThemeService, sauvegarde /api/settings/customization.
public sealed class SettingsPage : LumarisPage
{
    private string _section = "appearance";
    private string _activeSubpart = "background";
    private bool _displayPrefsLoaded;
    private bool _densityCompact;
    private bool _reduceMotion;
    private string _notesLayout = "list";
    private string _notesSort = "gradeDate";
    private string _homeworkGrouping = "day";
    private bool _serverBusy;
    private bool _serverStatusAttempted;
    private string? _serverBusyAction;
    private JsonObject? _serverDiagnostics;
    private JsonObject? _serverStats;
    private string? _serverMessage;
    private bool _serverMessageIsError;
    private bool _translationSettingsLoaded;
    private bool _translationSettingsLoading;
    private string _translationModelId = "";
    private string _translationTargetCode = "en";
    private List<JsonObject> _translationModels = new();
    private string? _translationSettingsError;
    private bool _translationSettingsIsSuccess;
    private string _bgType = "gradient";
    private string _gradStyle = "diffuse";
    private string _orientation = "135deg";
    private Color _c1 = Color.FromArgb(255, 0x04, 0x07, 0x0F);
    private Color _c2 = Color.FromArgb(255, 0x0B, 0x25, 0x40);
    private Color _c3 = Color.FromArgb(255, 0x1B, 0x4E, 0x8C);
    private Color _solid = Color.FromArgb(255, 0x04, 0x07, 0x0F);
    private string _fontWeight = "500";
    private double _fontSize = 16;

    private static readonly string[] Orientations = { "0deg", "45deg", "90deg", "135deg", "180deg", "225deg", "270deg", "315deg" };
    private static readonly (string Key, string Label)[] Weights =
        { ("400", "Normal"), ("500", "Moyen"), ("600", "Semibold"), ("700", "Gras"), ("800", "Très gras") };
    private static readonly double[] FontSizes = { 14, 15, 16, 17, 18, 20, 22, 24, 26, 28 };

    private readonly StackPanel _root;
    private readonly StackPanel _categoryNav;
    private readonly ScrollViewer _contentScroller;
    private readonly Dictionary<string, FrameworkElement> _subpartAnchors = new();
    private InfoBar? _error;
    private Button? _saveBtn;
    private TextBlock? _displayPrefsStatus;

    public SettingsPage()
    {
        var shell = new Grid { RowSpacing = 10, Margin = new Thickness(16, 8, 16, 12) };
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _categoryNav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _contentScroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 14, MaxWidth = 720 };
        _contentScroller.Content = _root;
        shell.Children.Add(_categoryNav);
        Grid.SetRow(_contentScroller, 1);
        shell.Children.Add(_contentScroller);
        Content = shell;

        _root.Children.Add(new TextBlock { Text = "Réglages", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });

        Loaded += async (_, _) =>
        {
            await LoadAsync();
            await LoadDisplayPreferencesAsync();
            Rebuild();
        };
    }

    private void Rebuild()
    {
        _root.Children.Clear();
        _categoryNav.Children.Clear();
        _subpartAnchors.Clear();
        foreach (var (key, label) in new[] { ("appearance", "Apparence"), ("interface", "Interface"), ("school", "École"), ("ai", "IA"), ("server", "Serveur") })
        {
            var category = key;
            var button = new Button
            {
                Content = label,
                Padding = new Thickness(14, 7, 14, 7),
                CornerRadius = new CornerRadius(14),
                Background = _section == key ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = _section == key ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            button.Click += (_, _) =>
            {
                _section = category;
                _activeSubpart = category switch { "appearance" => "background", "interface" => "interface", "school" => "notes", "ai" => "ai-translation", _ => "server-overview" };
                _contentScroller.ChangeView(null, 0, null, true);
                Rebuild();
            };
            _categoryNav.Children.Add(button);
        }

        var title = _section switch { "appearance" => "Apparence", "interface" => "Interface", "school" => "École", "ai" => "IA", _ => "Serveur" };
        _root.Children.Add(new TextBlock { Text = title, FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });

        var parts = _section == "appearance"
            ? new[] { ("background", "Arrière-plan"), ("typography", "Typographie") }
            : _section == "interface"
                ? new[] { ("interface", "Interface"), ("accessibility", "Accessibilité") }
                : _section == "school"
                    ? new[] { ("notes", "Notes"), ("homework", "Devoirs"), ("task-fields", "Champs des tâches") }
                    : _section == "ai"
                        ? new[] { ("ai-translation", "Traducteur") }
                        : new[] { ("server-overview", "État du service"), ("server-updates", "Mises à jour") };
        var subpartButton = new Button { Content = $"Sous-partie · {parts.FirstOrDefault(p => p.Item1 == _activeSubpart).Item2 ?? parts[0].Item2}" };
        var subpartFlyout = new MenuFlyout();
        foreach (var (id, label) in parts)
        {
            var partId = id;
            var item = new MenuFlyoutItem { Text = label, Icon = partId == _activeSubpart ? new SymbolIcon(Symbol.Accept) : null };
            item.Click += (_, _) =>
            {
                _activeSubpart = partId;
                subpartButton.Content = $"Sous-partie · {label}";
                foreach (var entry in subpartFlyout.Items.OfType<MenuFlyoutItem>())
                    entry.Icon = entry.Text == label ? new SymbolIcon(Symbol.Accept) : null;
                ScrollToSubpart(partId);
            };
            subpartFlyout.Items.Add(item);
        }
        subpartButton.Flyout = subpartFlyout;
        _root.Children.Add(subpartButton);

        if (_section == "server")
        {
            RebuildServerSettings();
            return;
        }

        if (_section == "ai")
        {
            RebuildAiSettings();
            return;
        }

        if (_section != "appearance")
        {
            RebuildDisplayPreferences();
            return;
        }

        // ---- Arrière-plan ----
        var bgCard = UiKit.Card(16);
        var bg = new StackPanel { Spacing = 12 };
        bg.Children.Add(SectionTitle("Arrière-plan"));

        // Type : segmented-like pills
        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (key, label) in new[] { ("gradient", "Dégradé"), ("solid", "Uni") })
        {
            var k = key;
            var btn = new Button
            {
                Content = label, Padding = new Thickness(16, 6, 16, 6), CornerRadius = new CornerRadius(14),
                Background = _bgType == k ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = _bgType == k ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            btn.Click += (_, _) => { _bgType = k; Rebuild(); };
            typeRow.Children.Add(btn);
        }
        bg.Children.Add(typeRow);

        if (_bgType == "gradient")
        {
            // Style linéaire, radial ou diffus
            var styleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (key, label) in new[] { ("linear", "Linéaire"), ("radial", "Radial"), ("diffuse", "Diffus") })
            {
                var k = key;
                var btn = new Button
                {
                    Content = label, Padding = new Thickness(14, 5, 14, 5), CornerRadius = new CornerRadius(12), FontSize = 12,
                    Background = _gradStyle == k ? UiKit.AccentStrong : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                    Foreground = _gradStyle == k ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
                };
                btn.Click += (_, _) => { _gradStyle = k; Rebuild(); };
                styleRow.Children.Add(btn);
            }
            bg.Children.Add(styleRow);

            if (_gradStyle == "linear")
            {
                var orientRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                foreach (var o in Orientations)
                {
                    var ov = o;
                    var btn = new Button
                    {
                        Content = o.Replace("deg", "°"), Padding = new Thickness(10, 4, 10, 4),
                        CornerRadius = new CornerRadius(10), FontSize = 11,
                        Background = _orientation == ov ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                        Foreground = _orientation == ov ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
                    };
                    btn.Click += (_, _) => { _orientation = ov; Preview(); };
                    orientRow.Children.Add(btn);
                }
                bg.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = orientRow });
            }

            bg.Children.Add(ColorRow(_gradStyle == "diffuse" ? "Fond · 1" : (_gradStyle == "radial" ? "Centre · 1" : "Départ · 1"), _c1, c => { _c1 = c; Preview(); }));
            bg.Children.Add(ColorRow(_gradStyle == "diffuse" ? "Halo · 2" : (_gradStyle == "radial" ? "Transition · 2" : "Étape · 2"), _c2, c => { _c2 = c; Preview(); }));
            bg.Children.Add(ColorRow(_gradStyle == "diffuse" ? "Halo · 3" : (_gradStyle == "radial" ? "Bord · 3" : "Fin · 3"), _c3, c => { _c3 = c; Preview(); }));
        }
        else
        {
            bg.Children.Add(ColorRow("Couleur unie", _solid, c => { _solid = c; Preview(); }));
        }
        UiKit.SetCardContent(bgCard, bg);
        _root.Children.Add(bgCard);
        _subpartAnchors["background"] = bgCard;

        // ---- Typographie ----
        var typoCard = UiKit.Card(16);
        var typo = new StackPanel { Spacing = 12 };
        typo.Children.Add(SectionTitle("Typographie"));

        var weightCombo = new ComboBox { Header = "Gras", Width = 220 };
        foreach (var (key, label) in Weights)
            weightCombo.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        for (var i = 0; i < weightCombo.Items.Count; i++)
            if (weightCombo.Items[i] is ComboBoxItem { Tag: string k } && k == _fontWeight) { weightCombo.SelectedIndex = i; break; }
        weightCombo.SelectionChanged += (_, _) =>
        {
            if (weightCombo.SelectedItem is ComboBoxItem { Tag: string k }) { _fontWeight = k; Preview(); }
        };
        typo.Children.Add(weightCombo);

        var sizeCombo = new ComboBox { Header = "Taille", Width = 220 };
        foreach (var s in FontSizes)
            sizeCombo.Items.Add(new ComboBoxItem { Content = $"{(int)s} pt", Tag = s });
        for (var i = 0; i < sizeCombo.Items.Count; i++)
            if (sizeCombo.Items[i] is ComboBoxItem { Tag: double d } && d == _fontSize) { sizeCombo.SelectedIndex = i; break; }
        sizeCombo.SelectionChanged += (_, _) =>
        {
            if (sizeCombo.SelectedItem is ComboBoxItem { Tag: double d }) { _fontSize = d; Preview(); }
        };
        typo.Children.Add(sizeCombo);
        UiKit.SetCardContent(typoCard, typo);
        _root.Children.Add(typoCard);
        _subpartAnchors["typography"] = typoCard;

        // ---- Sauvegarde ----
        _saveBtn = new Button { Content = "Enregistrer les réglages", HorizontalAlignment = HorizontalAlignment.Left };
        _saveBtn.Click += async (_, _) => await SaveAsync();
        _root.Children.Add(_saveBtn);

        _error = UiKit.ErrorBar(null);
        _root.Children.Add(_error!);
    }

    private void RebuildAiSettings()
    {
        var card = UiKit.Card(16);
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(SectionTitle("Traducteur des chapitres"));
        content.Children.Add(new TextBlock
        {
            Text = "L’app Windows utilise Gemini via le modèle configuré ici. Le traducteur local intégré au navigateur n’est pas disponible dans cette app. Le texte n’est transmis au fournisseur qu’au lancement d’une traduction.",
            FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        var model = new ComboBox { Header = "Modèle Gemini", HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 340, IsEnabled = !_translationSettingsLoading };
        model.Items.Add(new ComboBoxItem { Content = _translationModels.Count == 0 ? "Aucun modèle Gemini disponible" : "Sélectionner un modèle", Tag = "" });
        foreach (var item in _translationModels)
        {
            var id = J.Str(item, "nativeId") is { Length: > 0 } native ? native : J.Str(item, "id");
            var label = J.Str(item, "label") is { Length: > 0 } named ? named : J.Str(item, "name") is { Length: > 0 } name ? name : id;
            model.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        }
        model.SelectedIndex = 0;
        for (var i = 1; i < model.Items.Count; i++)
            if (model.Items[i] is ComboBoxItem { Tag: string value } && value == _translationModelId) { model.SelectedIndex = i; break; }
        model.SelectionChanged += (_, _) => { if (model.SelectedItem is ComboBoxItem { Tag: string value }) _translationModelId = value; };
        content.Children.Add(model);
        var target = new ComboBox { Header = "Langue cible par défaut", MinWidth = 260 };
        foreach (var (code, label) in new[] { ("en", "Anglais"), ("fr", "Français"), ("es", "Espagnol"), ("de", "Allemand"), ("it", "Italien"), ("pt", "Portugais"), ("ja", "Japonais"), ("zh", "Chinois simplifié"), ("ar", "Arabe"), ("la", "Latin") })
            target.Items.Add(new ComboBoxItem { Content = label, Tag = code });
        for (var i = 0; i < target.Items.Count; i++)
            if (target.Items[i] is ComboBoxItem { Tag: string value } && value == _translationTargetCode) { target.SelectedIndex = i; break; }
        target.SelectionChanged += (_, _) => { if (target.SelectedItem is ComboBoxItem { Tag: string value }) _translationTargetCode = value; };
        content.Children.Add(target);
        if (_translationSettingsLoading)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
            row.Children.Add(new ProgressRing { Width = 18, Height = 18, IsActive = true });
            row.Children.Add(new TextBlock { Text = "Chargement du catalogue Gemini…", FontSize = 12, Foreground = UiKit.SecondaryText });
            content.Children.Add(row);
        }
        else if (_translationSettingsError != null)
            content.Children.Add(new InfoBar { Message = _translationSettingsError, Severity = _translationSettingsIsSuccess ? InfoBarSeverity.Success : InfoBarSeverity.Warning, IsOpen = true, IsClosable = false });
        var save = new Button { Content = "Enregistrer les réglages du traducteur", HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !_translationSettingsLoading };
        save.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_translationModelId)) { _translationSettingsError = "Choisis un modèle Gemini disponible."; _translationSettingsIsSuccess = false; Rebuild(); return; }
            save.IsEnabled = false;
            try
            {
                await Api.SaveWorkspacePrefAsync("translation.config", new JsonObject { ["provider"] = "gemini", ["model"] = _translationModelId, ["target"] = _translationTargetCode });
                _translationSettingsError = "Réglages enregistrés."; _translationSettingsIsSuccess = true; _translationSettingsLoaded = true;
            }
            catch (Exception ex) { _translationSettingsError = "Enregistrement impossible : " + ex.Message; _translationSettingsIsSuccess = false; }
            finally { save.IsEnabled = true; Rebuild(); }
        };
        content.Children.Add(save);
        UiKit.SetCardContent(card, content); _root.Children.Add(card); _subpartAnchors["ai-translation"] = card;
        if (!_translationSettingsLoaded && !_translationSettingsLoading) _ = LoadTranslationSettingsAsync();
    }

    private async Task LoadTranslationSettingsAsync()
    {
        _translationSettingsLoading = true;
        if (_section == "ai") Rebuild();
        try
        {
            var prefsTask = Api.WorkspacePrefsAsync();
            var modelsTask = Api.AiModelsAsync("gemini");
            await Task.WhenAll(prefsTask, modelsTask);
            var prefs = await prefsTask;
            if (prefs["translation.config"] is JsonObject entry && entry["value"] is JsonObject value)
            {
                _translationModelId = J.Str(value, "model");
                if (J.Str(value, "target") is { Length: > 0 } target) _translationTargetCode = target;
            }
            _translationModels = await modelsTask;
            _translationSettingsLoaded = true;
            _translationSettingsError = _translationModels.Count == 0 ? "Aucun modèle disponible. Configure d’abord une clé Gemini dans les réglages IA du site ou de ton compte." : null;
            _translationSettingsIsSuccess = false;
        }
        catch (Exception ex) { _translationSettingsError = "Catalogue Gemini indisponible : " + ex.Message; _translationSettingsIsSuccess = false; _translationSettingsLoaded = true; }
        finally { _translationSettingsLoading = false; if (_section == "ai") Rebuild(); }
    }

    private void RebuildServerSettings()
    {
        var statusCard = UiKit.Card(16);
        var status = new StackPanel { Spacing = 10 };
        status.Children.Add(SectionTitle("État du service"));
        status.Children.Add(new TextBlock
        {
            Text = "Consulte l’état des services Lumaris, des bases de données et du stockage associés à ton compte.",
            FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        var refresh = new Button { Content = "Actualiser les diagnostics", HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !_serverBusy };
        refresh.Click += async (_, _) => await LoadServerStatusAsync();
        status.Children.Add(refresh);
        if (_serverBusy)
        {
            var busyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            busyRow.Children.Add(new ProgressRing { Width = 20, Height = 20, IsActive = true });
            busyRow.Children.Add(new TextBlock { Text = _serverBusyAction ?? "Vérification en cours…", Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
            status.Children.Add(busyRow);
        }
        if (_serverDiagnostics != null)
        {
            var checkedAt = J.Str(_serverDiagnostics, "checked_at");
            status.Children.Add(new TextBlock { Text = checkedAt.Length > 0 ? $"Vérifié le {checkedAt}" : "Diagnostic reçu", FontSize = 12, Foreground = UiKit.SecondaryText });
            var workers = J.Objects(_serverDiagnostics["workers"]);
            var available = workers.Count(w => J.Bool(w, "exists"));
            status.Children.Add(new TextBlock { Text = $"Services détectés · {available} / {workers.Count}", FontSize = 14, Foreground = UiKit.PrimaryText });
            foreach (var item in workers)
            {
                var name = FriendlyServerName(J.Str(item, "worker"), J.Str(item, "name"));
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
                line.Children.Add(new FontIcon { Glyph = J.Bool(item, "exists") ? "\uE73E" : "\uE711", Foreground = J.Bool(item, "exists") ? new SolidColorBrush(Color.FromArgb(255, 0x47, 0xC2, 0x78)) : new SolidColorBrush(Color.FromArgb(255, 0xF2, 0xA6, 0x3A)), FontSize = 14 });
                line.Children.Add(new TextBlock { Text = name, Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new TextBlock { Text = J.Bool(item, "exists") ? "Disponible" : "Indisponible", FontSize = 12, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
                status.Children.Add(line);
            }
            if (_serverStats?["d1"] is JsonObject d1)
            {
                var dbs = J.Objects(d1["items"]);
                var dbAvailable = dbs.Count(d => J.Bool(d, "available"));
                var bytes = Number(d1["totalBytes"]);
                status.Children.Add(new TextBlock { Text = $"Données · {dbAvailable} bases disponibles sur {J.Int(d1, "databaseCount")} · {UiKit.FormatSize(bytes)} utilisés", FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
                foreach (var db in dbs)
                {
                    var dbRow = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 2, 0, 2) };
                    dbRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    dbRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    dbRow.Children.Add(new TextBlock { Text = J.Str(db, "label"), FontSize = 12, Foreground = UiKit.PrimaryText, TextTrimming = TextTrimming.CharacterEllipsis });
                    dbRow.Children.Add(new TextBlock { Text = J.Bool(db, "available") ? UiKit.FormatSize(Number(db["bytes"])) : "Non reliée", FontSize = 12, Foreground = UiKit.SecondaryText });
                    Grid.SetColumn(dbRow.Children[1], 1); status.Children.Add(dbRow);
                }
            }
            if (_serverStats?["ai"] is JsonObject ai)
            {
                var daily = J.Dict(ai["daily"]);
                var used = Number(daily["used"]);
                var unit = J.OptStr(daily, "unit") ?? "unités";
                var limit = Number(daily["limit"]);
                status.Children.Add(new TextBlock
                {
                    Text = daily["used"] is JsonValue ? $"IA · {used:N0} {unit} utilisés aujourd’hui{(limit > 0 ? $" sur {limit:N0}" : "")}" : "IA · statistiques d’usage indisponibles",
                    FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
                });
            }
            if (_serverStats?["workers"] is JsonObject workerStats)
                AppendWorkerUsage(status, workerStats);
            if (_serverDiagnostics["fleet_error"] != null || J.OptStr(J.Dict(_serverDiagnostics["resources"]), "error") != null)
                status.Children.Add(new TextBlock { Text = "Une partie des diagnostics n’a pas répondu. Réessaie dans un instant.", FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(255, 0xF2, 0xA6, 0x3A)), TextWrapping = TextWrapping.Wrap });
        }
        UiKit.SetCardContent(statusCard, status);
        _root.Children.Add(statusCard);
        _subpartAnchors["server-overview"] = statusCard;

        var updatesCard = UiKit.Card(16);
        var updates = new StackPanel { Spacing = 10 };
        updates.Children.Add(SectionTitle("Mises à jour"));
        updates.Children.Add(new TextBlock
        {
            Text = "Lance une mise à jour ou une vérification du service choisi. L’opération peut prendre quelques instants ; garde Lumaris ouvert jusqu’au résultat.",
            FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        var actions = new (string Id, string Title, string Description)[]
        {
            ("all", "Tout Lumaris", "Vérifier et mettre à jour l’ensemble des services."),
            ("main", "Workspace Lumaris", "Mettre à jour le service principal du workspace."),
            ("ai", "Intelligence artificielle", "Mettre à jour le service IA et ses fonctions associées."),
            ("vocal", "Assistant vocal Luma", "Mettre à jour le service vocal."),
            ("school", "ÉcoleDirecte", "Mettre à jour la synchronisation et les données scolaires."),
            ("files", "Fichiers", "Mettre à jour le service de fichiers et de stockage."),
            ("quiz", "LumaQuiz", "Mettre à jour les parties et sessions de quiz."),
            ("account", "Compte et connexion", "Mettre à jour le service de compte et de connexion."),
            ("automation", "Automatisations", "Mettre à jour les tâches automatiques."),
            ("gateway", "Passerelle IA", "Mettre à jour la passerelle utilisée par les modèles IA."),
            ("database", "Bases de données", "Actualiser les ressources de données du compte."),
            ("updater", "Service de mise à jour", "Mettre à jour le gestionnaire des services Lumaris."),
        };
        foreach (var (id, title, description) in actions)
        {
            var actionId = id;
            var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var copy = new StackPanel { Spacing = 2 };
            copy.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
            copy.Children.Add(new TextBlock { Text = description, FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(copy);
            var button = new Button { Content = "Lancer", IsEnabled = !_serverBusy, MinWidth = 82, VerticalAlignment = VerticalAlignment.Center };
            button.Click += async (_, _) => await RunServerActionAsync(actionId, title);
            Grid.SetColumn(button, 1); row.Children.Add(button);
            updates.Children.Add(row);
        }
        UiKit.SetCardContent(updatesCard, updates);
        _root.Children.Add(updatesCard);
        _subpartAnchors["server-updates"] = updatesCard;

        var error = UiKit.ErrorBar(null);
        error.Tag = "server-error";
        if (_serverMessage != null)
        {
            error.Message = _serverMessage;
            error.Severity = _serverMessageIsError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
            error.IsOpen = true;
        }
        _root.Children.Add(error);
        if (!_serverStatusAttempted && !_serverBusy)
            _ = LoadServerStatusAsync();
    }

    private static string FriendlyServerName(string worker, string fallback)
    {
        var name = (worker + " " + fallback).ToLowerInvariant();
        if (name.Contains("luma-client") || name.Contains("vocal")) return "Assistant vocal Luma";
        if (name.Contains("ai-client") || name.Contains("gateway")) return "Intelligence artificielle";
        if (name.Contains("ed-client") || name.Contains("school")) return "Synchronisation ÉcoleDirecte";
        if (name.Contains("mega") || name.Contains("file")) return "Fichiers et stockage";
        if (name.Contains("quiz")) return "LumaQuiz";
        if (name.Contains("auth") || name.Contains("account")) return "Compte et connexion";
        if (name.Contains("cron")) return "Automatisations";
        if (name.Contains("main-client") || name.Contains("main")) return "Workspace Lumaris";
        if (name.Contains("update")) return "Gestionnaire de mise à jour";
        return string.IsNullOrWhiteSpace(fallback) ? "Service Lumaris" : fallback;
    }

    private static long Number(JsonNode? node)
    {
        if (node is not JsonValue value) return 0;
        if (value.TryGetValue<long>(out var l)) return l;
        if (value.TryGetValue<int>(out var i)) return i;
        if (value.TryGetValue<double>(out var d) && double.IsFinite(d)) return (long)d;
        return long.TryParse(value.ToString(), out var parsed) ? parsed : 0;
    }

    private static void AppendWorkerUsage(StackPanel status, JsonObject stats)
    {
        status.Children.Add(new TextBlock { Text = "Requêtes des services · 30 derniers jours", FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, Margin = new Thickness(0, 7, 0, 0) });
        if (!J.Bool(stats, "available"))
        {
            status.Children.Add(new TextBlock { Text = "Graphique indisponible pour le moment. Les autres diagnostics restent consultables.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
            return;
        }
        var points = J.Objects(stats["daily"]);
        var today = Number(stats["requestsToday"]);
        var total = Number(stats["requests30d"]);
        var errors = Number(stats["errors30d"]);
        var dailyLimit = Number(stats["dailyLimitReference"]);
        status.Children.Add(new TextBlock
        {
            Text = $"Aujourd’hui · {today:N0}  |  30 jours · {total:N0}  |  erreurs · {errors:N0}  |  repère gratuit partagé · {dailyLimit:N0}/jour",
            FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        if (points.Count == 0) return;
        var peak = Math.Max(1, points.Max(p => Number(p["requests"])));
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Height = 68, VerticalAlignment = VerticalAlignment.Bottom };
        foreach (var point in points.TakeLast(30))
        {
            var requests = Number(point["requests"]);
            var date = J.Str(point, "date");
            var bar = new Border
            {
                Width = 8, Height = Math.Max(3.0, 54.0 * requests / peak),
                CornerRadius = new CornerRadius(3, 3, 0, 0), Background = UiKit.Accent,
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            ToolTipService.SetToolTip(bar, $"{date} · {requests:N0} requêtes · {Number(point["errors"]):N0} erreurs");
            var column = new Grid { Height = 60, Width = 8, VerticalAlignment = VerticalAlignment.Bottom };
            column.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(3) });
            column.Children.Add(bar);
            bars.Children.Add(column);
        }
        status.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = bars });
        status.Children.Add(new TextBlock { Text = "Volumes agrégés par Cloudflare, susceptibles d’être estimés. Le repère gratuit est indicatif et partagé par le compte.", FontSize = 10, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
    }

    private async Task LoadServerStatusAsync()
    {
        if (_serverBusy) return;
        _serverStatusAttempted = true;
        _serverBusy = true; _serverBusyAction = "Lecture des diagnostics et des statistiques…"; Rebuild();
        try
        {
            var results = await Task.WhenAll(Api.ServerDiagnosticsAsync(), Api.SettingsStatsAsync());
            _serverDiagnostics = results[0]; _serverStats = results[1];
        }
        catch (Exception ex) { ShowServerError(ex.Message); }
        finally { _serverBusy = false; _serverBusyAction = null; Rebuild(); }
    }

    private async Task RunServerActionAsync(string action, string title)
    {
        if (_serverBusy) return;
        if (action == "all")
        {
            var dialog = new ContentDialog
            {
                Title = "Mettre à jour tous les services ?",
                Content = "Cela peut interrompre brièvement certaines fonctions Lumaris pendant le déploiement.",
                PrimaryButtonText = "Continuer",
                CloseButtonText = "Annuler",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        _serverBusy = true; _serverBusyAction = $"Opération en cours · {title}"; Rebuild();
        try
        {
            var result = await Api.ServerActionAsync(action);
            try { _serverDiagnostics = await Api.ServerDiagnosticsAsync(); _serverStatusAttempted = true; }
            catch { /* L’action peut réussir même si le diagnostic suivant échoue. */ }
            var detail = J.Dict(result["result"]);
            var message = J.OptStr(detail, "message") ?? J.OptStr(detail, "status") ?? "La demande a été traitée.";
            ShowServerInfo($"{title} · {message}");
        }
        catch (Exception ex) { ShowServerError(ex.Message); }
        finally { _serverBusy = false; _serverBusyAction = null; Rebuild(); }
    }

    private void ShowServerError(string message)
    {
        _serverMessage = message; _serverMessageIsError = true;
        if (_root.Children.OfType<InfoBar>().FirstOrDefault(e => Equals(e.Tag, "server-error")) is { } bar)
        { bar.Severity = InfoBarSeverity.Error; bar.Message = message; bar.IsOpen = true; }
    }

    private void ShowServerInfo(string message)
    {
        _serverMessage = message; _serverMessageIsError = false;
        if (_root.Children.OfType<InfoBar>().FirstOrDefault(e => Equals(e.Tag, "server-error")) is { } bar)
        { bar.Severity = InfoBarSeverity.Success; bar.Message = message; bar.IsOpen = true; }
    }

    private static TextBlock SectionTitle(string t) => new()
    {
        Text = t, FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 15, Foreground = UiKit.PrimaryText,
    };

    private void RebuildDisplayPreferences()
    {
        var interfaceCard = UiKit.Card(16);
        var interfaceContent = new StackPanel { Spacing = 12 };
        interfaceContent.Children.Add(SectionTitle("Interface"));
        var density = new ComboBox { Header = "Densité", Width = 260 };
        density.Items.Add(new ComboBoxItem { Content = "Confortable", Tag = "comfortable" });
        density.Items.Add(new ComboBoxItem { Content = "Compacte", Tag = "compact" });
        density.SelectedIndex = _densityCompact ? 1 : 0;
        density.SelectionChanged += async (_, _) =>
        {
            if (density.SelectedItem is ComboBoxItem { Tag: string value })
            {
                _densityCompact = value == "compact";
                await SaveDisplayPreferencesAsync();
            }
        };
        interfaceContent.Children.Add(density);
        UiKit.SetCardContent(interfaceCard, interfaceContent);
        _root.Children.Add(interfaceCard);
        _subpartAnchors["interface"] = interfaceCard;

        var accessibilityCard = UiKit.Card(16);
        var accessibility = new StackPanel { Spacing = 12 };
        accessibility.Children.Add(SectionTitle("Accessibilité"));
        var reduceMotion = new ToggleSwitch { Header = "Réduire les animations", IsOn = _reduceMotion };
        reduceMotion.Toggled += async (_, _) =>
        {
            _reduceMotion = reduceMotion.IsOn;
            await SaveDisplayPreferencesAsync();
        };
        accessibility.Children.Add(reduceMotion);
        UiKit.SetCardContent(accessibilityCard, accessibility);
        _root.Children.Add(accessibilityCard);
        _subpartAnchors["accessibility"] = accessibilityCard;

        var notesCard = UiKit.Card(16);
        var notes = new StackPanel { Spacing = 12 };
        notes.Children.Add(SectionTitle("Notes"));
        var notesLayout = new ComboBox { Header = "Présentation", Width = 280 };
        notesLayout.Items.Add(new ComboBoxItem { Content = "Liste chronologique", Tag = "list" });
        notesLayout.Items.Add(new ComboBoxItem { Content = "Tableau par matière", Tag = "table" });
        notesLayout.SelectedIndex = _notesLayout == "table" ? 1 : 0;
        notesLayout.SelectionChanged += async (_, _) =>
        {
            if (notesLayout.SelectedItem is ComboBoxItem { Tag: string value })
            {
                _notesLayout = value;
                await SaveDisplayPreferencesAsync();
            }
        };
        notes.Children.Add(notesLayout);
        var notesSort = new ComboBox { Header = "Trier par", Width = 280 };
        notesSort.Items.Add(new ComboBoxItem { Content = "Date de la note", Tag = "gradeDate" });
        notesSort.Items.Add(new ComboBoxItem { Content = "Date d’ajout", Tag = "addedAt" });
        notesSort.SelectedIndex = _notesSort == "addedAt" ? 1 : 0;
        notesSort.SelectionChanged += async (_, _) =>
        {
            if (notesSort.SelectedItem is ComboBoxItem { Tag: string value })
            {
                _notesSort = value;
                await SaveDisplayPreferencesAsync();
            }
        };
        notes.Children.Add(notesSort);
        UiKit.SetCardContent(notesCard, notes);
        _root.Children.Add(notesCard);
        _subpartAnchors["notes"] = notesCard;

        var homeworkCard = UiKit.Card(16);
        var homework = new StackPanel { Spacing = 12 };
        homework.Children.Add(SectionTitle("Devoirs"));
        var grouping = new ComboBox { Header = "Regrouper par défaut", Width = 280 };
        grouping.Items.Add(new ComboBoxItem { Content = "Jour", Tag = "day" });
        grouping.Items.Add(new ComboBoxItem { Content = "Matière", Tag = "subject" });
        grouping.Items.Add(new ComboBoxItem { Content = "Type", Tag = "type" });
        grouping.SelectedIndex = _homeworkGrouping == "subject" ? 1 : _homeworkGrouping == "type" ? 2 : 0;
        grouping.SelectionChanged += async (_, _) =>
        {
            if (grouping.SelectedItem is ComboBoxItem { Tag: string value })
            {
                _homeworkGrouping = value;
                await SaveDisplayPreferencesAsync();
            }
        };
        homework.Children.Add(grouping);
        UiKit.SetCardContent(homeworkCard, homework);
        _root.Children.Add(homeworkCard);
        _subpartAnchors["homework"] = homeworkCard;

        var taskFieldsCard = UiKit.Card(16);
        var taskFields = new StackPanel { Spacing = 8 };
        taskFields.Children.Add(SectionTitle("Champs des tâches"));
        taskFields.Children.Add(new TextBlock
        {
            Text = "Un champ masqué n’est plus affiché ni modifiable. Ses données restent enregistrées et reviennent si vous le réactivez.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = UiKit.SecondaryText,
        });
        foreach (var (key, label) in Store.TaskFieldOptions)
        {
            var toggle = new ToggleSwitch { Header = label, IsOn = Store.TaskFieldIsVisible(key) };
            toggle.Toggled += async (_, _) =>
            {
                try
                {
                    await Store.SetTaskFieldVisibilityAsync(key, toggle.IsOn);
                    if (_displayPrefsStatus != null) _displayPrefsStatus.Text = "Champs synchronisés avec Lumaris.";
                }
                catch (Exception ex)
                {
                    if (_displayPrefsStatus != null) _displayPrefsStatus.Text = $"Synchronisation impossible : {ex.Message}";
                }
            };
            taskFields.Children.Add(toggle);
        }
        UiKit.SetCardContent(taskFieldsCard, taskFields);
        _root.Children.Add(taskFieldsCard);
        _subpartAnchors["task-fields"] = taskFieldsCard;

        // Keep each major settings category on its own screen. The shared
        // preference record still saves all values together, but the visible
        // subpart menu must only point at cards in the current category.
        if (_section == "interface")
        {
            _root.Children.Remove(notesCard);
            _root.Children.Remove(homeworkCard);
            _root.Children.Remove(taskFieldsCard);
            _subpartAnchors.Remove("notes");
            _subpartAnchors.Remove("homework");
            _subpartAnchors.Remove("task-fields");
        }
        else
        {
            _root.Children.Remove(interfaceCard);
            _root.Children.Remove(accessibilityCard);
            _subpartAnchors.Remove("interface");
            _subpartAnchors.Remove("accessibility");
        }

        var privacy = new TextBlock
        {
            Text = "Les préférences sont synchronisées entre le site et les appareils connectés.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = UiKit.SecondaryText,
        };
        _root.Children.Add(privacy);
        _displayPrefsStatus = new TextBlock
        {
            Text = _displayPrefsLoaded ? "" : "Préférences hors ligne : les changements ne sont pas synchronisés.",
            FontSize = 12, Foreground = UiKit.SecondaryText,
        };
        _root.Children.Add(_displayPrefsStatus);
    }

    private void ScrollToSubpart(string partId)
    {
        if (_subpartAnchors.TryGetValue(partId, out var anchor)) anchor.StartBringIntoView();
    }

    private async Task LoadDisplayPreferencesAsync()
    {
        try
        {
            var prefs = await Api.WorkspacePrefsAsync();
            if (prefs[Store.TaskFieldsSetting] is JsonObject taskFieldsEntry && taskFieldsEntry["value"] is JsonObject taskFieldsValue)
                Store.ApplyTaskFieldVisibility(taskFieldsValue);
            if (prefs["app.settings.display"] is JsonObject entry && entry["value"] is JsonObject value)
            {
                _densityCompact = J.Str(value, "density") == "compact";
                try { _reduceMotion = value["reduceMotion"]?.GetValue<bool>() ?? false; } catch { _reduceMotion = false; }
                UiKit.CompactDensity = _densityCompact;
                UiKit.ReduceMotion = _reduceMotion;
                _notesLayout = J.Str(value, "notesLayout") == "subject" ? "table" : "list";
                _notesSort = J.Str(value, "notesSort") == "addedAt" ? "addedAt" : "gradeDate";
                var grouping = J.Str(value, "homeworkGrouping");
                _homeworkGrouping = grouping is "subject" or "type" ? grouping : "day";
            }
            _displayPrefsLoaded = true;
        }
        catch { _displayPrefsLoaded = false; }
    }

    private async Task SaveDisplayPreferencesAsync()
    {
        if (!_displayPrefsLoaded) return;
        UiKit.CompactDensity = _densityCompact;
        UiKit.ReduceMotion = _reduceMotion;
        try
        {
            var value = new JsonObject
            {
                ["density"] = _densityCompact ? "compact" : "comfortable",
                ["reduceMotion"] = _reduceMotion,
                ["notesLayout"] = _notesLayout == "table" ? "subject" : "list",
                ["notesSort"] = _notesSort,
                ["homeworkGrouping"] = _homeworkGrouping,
            };
            await Api.SaveWorkspacePrefAsync("app.settings.display", value);
            if (_displayPrefsStatus != null) _displayPrefsStatus.Text = "Préférences synchronisées avec Lumaris.";
        }
        catch (Exception ex)
        {
            if (_displayPrefsStatus != null) _displayPrefsStatus.Text = $"Synchronisation impossible : {ex.Message}";
        }
    }

    private StackPanel ColorRow(string label, Color current, Action<Color> onChange)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(new TextBlock { Text = label, Width = 160, FontSize = 13, Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center });
        var picker = new ColorPicker
        {
            Color = current, IsAlphaEnabled = false, IsMoreButtonVisible = false,
            Width = 260, HorizontalAlignment = HorizontalAlignment.Left,
        };
        picker.ColorChanged += (_, e) => onChange(e.NewColor);
        row.Children.Add(picker);
        return row;
    }

    private JsonObject Payload() => new()
    {
        ["background_type"] = _bgType,
        ["background_gradient_style"] = _gradStyle,
        ["background_gradient_orientation"] = _orientation,
        ["background_color_1"] = Hex(_c1),
        ["background_color_2"] = Hex(_c2),
        ["background_color_3"] = Hex(_c3),
        ["background_solid_color"] = Hex(_solid),
        ["background_font_weight"] = _fontWeight,
        ["background_font_size"] = _fontSize,
    };

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// Aperçu live — applique le thème immédiatement comme le web.
    private void Preview()
    {
        ThemeService.Apply(Payload());
    }

    private async Task LoadAsync()
    {
        try
        {
            var s = await Api.CustomizationAsync();
            if (s.Count == 0) return;
            if (J.SettingStr(s, "background_type") is { Length: > 0 } bt) _bgType = bt;
            if (J.SettingStr(s, "gradient_style", "background_gradient_style") is { Length: > 0 } gs) _gradStyle = gs;
            if (J.SettingStr(s, "gradient_orientation", "background_gradient_orientation") is { Length: > 0 } go) _orientation = go;
            if (J.Hex(J.SettingStr(s, "color1", "background_color_1")) is { } c1) _c1 = c1;
            if (J.Hex(J.SettingStr(s, "color2", "background_color_2")) is { } c2) _c2 = c2;
            if (J.Hex(J.SettingStr(s, "color3", "background_color_3")) is { } c3) _c3 = c3;
            if (J.Hex(J.SettingStr(s, "solid_color", "background_solid_color")) is { } cs) _solid = cs;
            if (J.SettingStr(s, "font_weight", "background_font_weight") is { Length: > 0 } fw) _fontWeight = fw;
            if (double.TryParse(J.SettingStr(s, "font_size", "background_font_size"), out var size) && size is >= 14 and <= 28)
                _fontSize = size;
        }
        catch { }
    }

    private async Task SaveAsync()
    {
        if (_saveBtn == null) return;
        _saveBtn.IsEnabled = false;
        if (_error != null) _error.IsOpen = false;
        try
        {
            await Api.SaveCustomizationAsync(Payload());
            ThemeService.Apply(Payload());
        }
        catch (Exception ex)
        {
            if (_error != null) { _error.IsOpen = true; _error.Message = ex.Message; }
        }
        _saveBtn.IsEnabled = true;
    }
}
