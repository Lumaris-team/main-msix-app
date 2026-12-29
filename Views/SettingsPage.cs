using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Réglages — miroir de SettingsView.swift : personnalisation du fond
/// (dégradé linéaire/radial ou uni, 3 couleurs, orientation) + typographie,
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
    private string _bgType = "gradient";
    private string _gradStyle = "linear";
    private string _orientation = "135deg";
    private Color _c1 = Color.FromArgb(255, 0x0B, 0x3F, 0x91);
    private Color _c2 = Color.FromArgb(255, 0x1C, 0x8C, 0xFF);
    private Color _c3 = Color.FromArgb(255, 0x8B, 0x5C, 0xF6);
    private Color _solid = Color.FromArgb(255, 0x08, 0x0F, 0x1A);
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
        foreach (var (key, label) in new[] { ("appearance", "Apparence"), ("interface", "Interface"), ("school", "École") })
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
                _activeSubpart = category == "appearance" ? "background" : category == "interface" ? "interface" : "notes";
                _contentScroller.ChangeView(null, 0, null, true);
                Rebuild();
            };
            _categoryNav.Children.Add(button);
        }

        var title = _section == "appearance" ? "Apparence" : _section == "interface" ? "Interface" : "École";
        _root.Children.Add(new TextBlock { Text = title, FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });

        var parts = _section == "appearance"
            ? new[] { ("background", "Arrière-plan"), ("typography", "Typographie") }
            : _section == "interface"
                ? new[] { ("interface", "Interface"), ("accessibility", "Accessibilité") }
                : new[] { ("notes", "Notes"), ("homework", "Devoirs") };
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
            // Style linéaire / radial
            var styleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (key, label) in new[] { ("linear", "Linéaire"), ("radial", "Radial") })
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

            bg.Children.Add(ColorRow("Couleur 1 (accent)", _c1, c => { _c1 = c; Preview(); }));
            bg.Children.Add(ColorRow("Couleur 3 (milieu)", _c3, c => { _c3 = c; Preview(); }));
            bg.Children.Add(ColorRow("Couleur 2 (fin)", _c2, c => { _c2 = c; Preview(); }));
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
            if (J.Str(s, "background_type") is { Length: > 0 } bt) _bgType = bt;
            if (J.Str(s, "background_gradient_style") is { Length: > 0 } gs) _gradStyle = gs;
            if (J.Str(s, "background_gradient_orientation") is { Length: > 0 } go) _orientation = go;
            if (J.Hex(J.Str(s, "background_color_1")) is { } c1) _c1 = c1;
            if (J.Hex(J.Str(s, "background_color_2")) is { } c2) _c2 = c2;
            if (J.Hex(J.Str(s, "background_color_3")) is { } c3) _c3 = c3;
            if (J.Hex(J.Str(s, "background_solid_color")) is { } cs) _solid = cs;
            if (J.Str(s, "background_font_weight") is { Length: > 0 } fw) _fontWeight = fw;
            var raw = s["background_font_size"];
            if (raw is JsonValue v)
            {
                if (v.TryGetValue<double>(out var d)) _fontSize = d;
                else if (v.TryGetValue<int>(out var i)) _fontSize = i;
                else if (v.TryGetValue<string>(out var str) && double.TryParse(str, out var pd)) _fontSize = pd;
            }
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
