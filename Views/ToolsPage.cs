using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Outils : calculatrice, convertisseur et traduction IA configurée pour le compte.
public sealed class ToolsPage : LumarisPage
{
    private int _section;
    private readonly StackPanel _host;

    public ToolsPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Outils", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        root.Children.Add(header);

        _pickerHost = new StackPanel();
        root.Children.Add(_pickerHost);
        RebuildPicker();

        _host = new StackPanel { Spacing = 10 };
        root.Children.Add(_host);

        Rebuild();
        Loaded += async (_, _) => await LoadTranslationPreferencesAsync();
    }

    private readonly StackPanel _pickerHost;
    private StackPanel? _histPanel;

    private void RebuildPicker()
    {
        if (_pickerHost == null) return;
        _pickerHost.Children.Clear();
        _pickerHost.Children.Add(UiKit.PillPicker(new[] { "Calculatrice", "Convertisseur", "Traducteur" }, _section, i =>
        {
            _section = i;
            RebuildPicker();
            Rebuild();
        }));
    }

    private void Rebuild()
    {
        _host.Children.Clear();
        if (_section == 0) BuildCalculator(); else if (_section == 1) BuildConverter(); else BuildTranslator();
    }

    // MARK: - Calculatrice

    private string _expr = "";
    private readonly List<JsonObject> _history = new();
    private TextBox _display = new() { Text = "0" };
    private TextBlock _lastResult = new();
    private bool _updatingExpression;
    private TextBox? _converterValueInput;
    private InfoBar? _converterError;
    private TextBlock? _converterResultText;
    private string? _convertError;
    private string _translationSource = "fr";
    private string _translationTarget = "en";
    private string _translationText = "";
    private string? _translationResult;
    private string? _translationError;
    private bool _translating;
    private bool _preserveTechnical = true;
    private TextBox? _translationInput;
    private Button? _translationCopy;

    private static readonly (string Key, string Label)[] Languages =
    {
        ("fr", "Français"), ("en", "Anglais"), ("es", "Espagnol"),
        ("de", "Allemand"), ("it", "Italien"), ("pt", "Portugais"), ("nl", "Néerlandais"),
        ("pl", "Polonais"), ("sv", "Suédois"), ("da", "Danois"), ("no", "Norvégien"),
        ("fi", "Finnois"), ("tr", "Turc"), ("ru", "Russe"), ("uk", "Ukrainien"),
        ("ar", "Arabe"), ("he", "Hébreu"), ("zh", "Chinois simplifié"), ("ja", "Japonais"),
        ("ko", "Coréen"), ("vi", "Vietnamien"), ("th", "Thaï"), ("la", "Latin"),
    };

    private void BuildCalculator()
    {
        _expr = "";
        _display = new TextBox
        {
            Text = "0", FontSize = 30, HorizontalContentAlignment = HorizontalAlignment.Right,
            Foreground = UiKit.PrimaryText, PlaceholderText = "Expression…",
        };
        _display.TextChanged += (_, _) =>
        {
            if (_updatingExpression) return;
            _expr = _display.Text;
        };
        _display.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Evaluate(); }
        };
        _lastResult = new TextBlock { FontSize = 12, Foreground = UiKit.SecondaryText, TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };

        var displayCard = UiKit.Card(16);
        var dp = new StackPanel { Spacing = 4 };
        dp.Children.Add(_display); dp.Children.Add(_lastResult);
        UiKit.SetCardContent(displayCard, dp);
        _host.Children.Add(displayCard);

        string[][] keys =
        {
            new[] { "C", "⌫", "%", "÷" },
            new[] { "7", "8", "9", "×" },
            new[] { "4", "5", "6", "−" },
            new[] { "1", "2", "3", "+" },
            new[] { "0", ".", "(", ")" },
            new[] { "=", "±", "π", "√" },
        };
        foreach (var row in keys)
        {
            var hr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            foreach (var k in row)
            {
                var key = k;
                var isOp = key is "÷" or "×" or "−" or "+" or "%";
                var isDanger = key is "C" or "⌫";
                var btn = new Button
                {
                    Content = key, FontSize = 18, Height = 52,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Background = key == "=" ? UiKit.Accent
                        : isOp ? new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF))
                        : new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
                    Foreground = key == "=" ? new SolidColorBrush(Colors.White)
                        : isDanger ? new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xFF, 0x80, 0xAB))
                        : UiKit.PrimaryText,
                };
                btn.Click += (_, _) => Press(key);
                hr.Children.Add(btn);
            }
            _host.Children.Add(hr);
        }

        // Historique cliquable (remplit _expr au clic)
        _histPanel = new StackPanel { Spacing = 6 };
        _host.Children.Add(_histPanel);
        RebuildHistory();

        _ = LoadHistoryAsync();
    }

    private void UpdateDisplay()
    {
        var value = _expr.Length == 0 ? "0" : _expr;
        if (_display.Text != value)
        {
            _updatingExpression = true;
            _display.Text = value;
            _display.SelectionStart = _display.Text.Length;
            _updatingExpression = false;
        }
        if (_history.Count > 0)
            _lastResult.Text = $"= {J.Str(_history[0], "result")}  •  {J.Str(_history[0], "calculation")}";
        else _lastResult.Text = "";
    }

    private void Press(string k)
    {
        switch (k)
        {
            case "C": _expr = ""; break;
            case "⌫": if (_expr.Length > 0) _expr = _expr[..^1]; break;
            case "±": _expr = _expr.StartsWith("-") ? _expr[1..] : "-" + _expr; break;
            case "π": _expr += "π"; break;
            case "√": _expr += "√("; break;
            case "=": Evaluate(); return;
            default: _expr += k; break;
        }
        UpdateDisplay();
    }

    private void Evaluate()
    {
        if (_expr.Length == 0) return;
        if (!CalcEval.TryEvaluate(_expr, out var value)) return;
        var text = value == Math.Floor(value) && Math.Abs(value) < 1e15
            ? ((long)value).ToString()
            : value.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture);
        var calc = _expr;
        _expr = text;
        _history.Insert(0, new JsonObject
        {
            ["calculation"] = calc, ["result"] = text,
            ["timestamp"] = DateTime.UtcNow.ToString("o"),
        });
        if (_history.Count > 30) _history.RemoveRange(30, _history.Count - 30);
        UpdateDisplay();
        RebuildHistory();
        _ = Api.CalcHistoryAddAsync(calc, text);
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var hist = await Api.CalcHistoryAsync();
            _history.Clear(); _history.AddRange(hist);
            RebuildHistory();
            UpdateDisplay();
        }
        catch { }
    }

    private void RebuildHistory()
    {
        if (_histPanel == null) return;
        _histPanel.Children.Clear();
        foreach (var h in _history.Take(30))
        {
            var calc = J.Str(h, "calculation");
            var result = J.Str(h, "result");
            var card = UiKit.Card(8);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = calc, FontSize = 11, Foreground = UiKit.SecondaryText, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(new TextBlock { Text = $"= {result}", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
            Grid.SetColumn(row.Children[1], 1);
            UiKit.SetCardContent(card, row);
            var r = result;
            card.PointerPressed += (_, _) => { _expr = r; UpdateDisplay(); };
            _histPanel.Children.Add(card);
        }
    }

    // MARK: - Convertisseur

    private string _ctype = "length";
    private string _from = "meter";
    private string _to = "kilometer";
    private string _valueText = "1";
    private string? _result;
    private bool _converting;

    private static readonly (string Key, string Label)[] Types =
    {
        ("length", "Longueur"), ("volume", "Volume"),
        ("capacity", "Capacité"), ("currency", "Devise"),
    };

    private static readonly Dictionary<string, (string Key, string Label)[]> Units = new()
    {
        ["length"] = new[] { ("meter","m"),("kilometer","km"),("centimeter","cm"),("millimeter","mm"),("micrometer","µm"),("inch","in"),("foot","ft"),("yard","yd"),("mile","mi"),("nautical-mile","nmi"),("light-year","al"),("parsec","pc") },
        ["volume"] = new[] { ("liter","L"),("milliliter","mL"),("cubic-meter","m³"),("cubic-centimeter","cm³"),("gallon-us","gal US"),("gallon-uk","gal UK"),("pint-us","pt US"),("quart-us","qt US"),("cup-us","cup US"),("tablespoon-us","c. à s."),("teaspoon-us","c. à c."),("fluid-ounce-us","fl oz US"),("barrel","baril") },
        ["capacity"] = new[] { ("liter","L"),("milliliter","mL"),("cubic-meter","m³"),("gallon-us","gal US"),("gallon-uk","gal UK"),("pint-us","pt US"),("quart-us","qt US"),("cup-us","cup US"),("decaliter","daL"),("hectoliter","hL"),("kiloliter","kL"),("peck","pichet"),("bushel","boisseau") },
        ["currency"] = new[] { ("EUR","€"),("USD","$"),("GBP","£"),("CHF","CHF"),("JPY","¥"),("CAD","CA$"),("AUD","A$"),("CNY","¥ CN"),("INR","₹"),("BRL","R$"),("MXN","MX$"),("TRY","₺") },
    };

    private void BuildTranslator()
    {
        var card = UiKit.Card(16);
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock { Text = "Traducteur", FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        content.Children.Add(new TextBlock { Text = "Windows utilise le modèle Gemini configuré dans Réglages → IA. Le mode de traduction locale du navigateur n’est pas disponible dans cette app. Le texte n’est transmis que lorsque tu lances la traduction.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        _translationInput = new TextBox { Header = "Texte source", Text = _translationText, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 150, MaxLength = 30000 };
        _translationInput.TextChanged += (_, _) =>
        {
            _translationText = _translationInput.Text; _translationResult = null;
            if (_translationCopy != null) _translationCopy.IsEnabled = false;
        };
        content.Children.Add(_translationInput);
        var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        choices.Children.Add(LanguagePicker("Depuis", _translationSource, value => _translationSource = value));
        choices.Children.Add(LanguagePicker("Vers", _translationTarget, value => _translationTarget = value));
        var swap = new Button { Content = "⇄", VerticalAlignment = VerticalAlignment.Bottom };
        swap.Click += (_, _) => { (_translationSource, _translationTarget) = (_translationTarget, _translationSource); BuildTranslator(); };
        choices.Children.Add(swap); content.Children.Add(choices);
        var technical = new CheckBox { Content = "Préserver les termes techniques", IsChecked = _preserveTechnical };
        technical.Toggled += (_, _) => _preserveTechnical = technical.IsChecked == true;
        content.Children.Add(technical);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var translate = new Button { Content = _translating ? "Traduction en cours…" : "Traduire", IsEnabled = !_translating };
        translate.Click += async (_, _) => await TranslateTextAsync();
        var copy = new Button { Content = "Copier", IsEnabled = !string.IsNullOrEmpty(_translationResult) };
        _translationCopy = copy;
        copy.Click += (_, _) => CopyTranslation();
        var clear = new Button { Content = "Effacer" };
        clear.Click += (_, _) => { _translationText = ""; _translationResult = null; _translationError = null; BuildTranslator(); };
        actions.Children.Add(translate); actions.Children.Add(copy); actions.Children.Add(clear); content.Children.Add(actions);
        if (!string.IsNullOrEmpty(_translationError)) content.Children.Add(UiKit.ErrorBar(_translationError));
        if (!string.IsNullOrEmpty(_translationResult))
            content.Children.Add(new TextBox { Header = "Traduction", Text = _translationResult, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 130 });
        UiKit.SetCardContent(card, content); _host.Children.Add(card);
    }

    private ComboBox LanguagePicker(string header, string current, Action<string> changed)
    {
        var picker = new ComboBox { Header = header, MinWidth = 210 };
        foreach (var (key, label) in Languages) picker.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        picker.SelectedIndex = Math.Max(0, Array.FindIndex(Languages, item => item.Key == current));
        picker.SelectionChanged += (_, _) => { if (picker.SelectedItem is ComboBoxItem { Tag: string value }) changed(value); };
        return picker;
    }

    private async Task TranslateTextAsync()
    {
        var text = _translationText.Trim();
        if (text.Length == 0 || _translating) return;
        if (_translationSource == _translationTarget) { _translationError = "Choisis deux langues différentes."; Rebuild(); return; }
        _translating = true; _translationError = null; _translationResult = null; Rebuild();
        try
        {
            _translationResult = await Api.TranslateAsync(text, _translationSource, _translationTarget, _preserveTechnical);
            if (string.IsNullOrWhiteSpace(_translationResult)) throw new InvalidOperationException("La traduction reçue est vide.");
        }
        catch (Exception ex) { _translationError = ex.Message; }
        finally { _translating = false; Rebuild(); }
    }

    private async Task LoadTranslationPreferencesAsync()
    {
        try
        {
            var prefs = await Api.WorkspacePrefsAsync();
            if (prefs["translation.config"] is JsonObject entry && entry["value"] is JsonObject value)
            {
                var target = J.Str(value, "target");
                if (Languages.Any(x => x.Key == target)) _translationTarget = target;
            }
            if (_section == 2) Rebuild();
        }
        catch { }
    }

    private void CopyTranslation()
    {
        if (string.IsNullOrEmpty(_translationResult)) return;
        var data = new Windows.ApplicationModel.DataTransfer.DataPackage(); data.SetText(_translationResult);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data); Windows.ApplicationModel.DataTransfer.Clipboard.Flush();
    }

    private void BuildConverter()
    {
        // Type
        var typeCard = UiKit.Card(14);
        var tp = new StackPanel { Spacing = 8 };
        tp.Children.Add(new TextBlock { Text = "Type", FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 13, Foreground = UiKit.PrimaryText });
        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (key, label) in Types)
        {
            var k = key;
            var sel = k == _ctype;
            var btn = new Button
            {
                Content = label, Padding = new Thickness(14, 6, 14, 6), CornerRadius = new CornerRadius(14),
                Background = sel ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = sel ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            btn.Click += (_, _) =>
            {
                _ctype = k;
                var list = Units[k];
                _from = list[0].Key;
                _to = list.Length > 1 ? list[1].Key : list[0].Key;
                _result = null;
                Rebuild();
            };
            typeRow.Children.Add(btn);
        }
        tp.Children.Add(typeRow);
        UiKit.SetCardContent(typeCard, tp);
        _host.Children.Add(typeCard);

        // Valeur + unités
        var valCard = UiKit.Card(14);
        var vp = new StackPanel { Spacing = 10 };
        _converterValueInput = new TextBox { Header = "Valeur", Text = _valueText, Width = 200 };
        _converterValueInput.TextChanged += (_, _) =>
        {
            _valueText = _converterValueInput.Text; _result = null; _convertError = null;
            if (_converterResultText != null) _converterResultText.Text = "";
            if (_converterError != null) _converterError.IsOpen = false;
        };
        vp.Children.Add(_converterValueInput);

        var unitsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var fromCombo = UnitCombo(_from, v => { _from = v; _result = null; });
        var swap = new Button { Content = "⇄", Padding = new Thickness(10, 6, 10, 6) };
        swap.Click += (_, _) => { (_from, _to) = (_to, _from); _result = null; Rebuild(); };
        var toCombo = UnitCombo(_to, v => { _to = v; _result = null; });
        unitsRow.Children.Add(fromCombo); unitsRow.Children.Add(swap); unitsRow.Children.Add(toCombo);
        vp.Children.Add(unitsRow);

        var convertBtn = new Button { Content = "Convertir" };
        convertBtn.Click += async (_, _) => await ConvertAsync();
        vp.Children.Add(convertBtn);

        var resultText = new TextBlock
        {
            Text = _result == null ? "" : $"= {_result}",
            FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.Accent,
        };
        _converterResultText = resultText;
        vp.Children.Add(resultText);
        _converterError = UiKit.ErrorBar(_convertError);
        vp.Children.Add(_converterError);
        UiKit.SetCardContent(valCard, vp);
        _host.Children.Add(valCard);
    }

    private ComboBox UnitCombo(string current, Action<string> onSelect)
    {
        var cb = new ComboBox { Width = 160, Header = "" };
        foreach (var (key, label) in Units[_ctype])
        {
            var item = new ComboBoxItem { Content = $"{label} ({key})", Tag = key };
            cb.Items.Add(item);
        }
        for (var i = 0; i < cb.Items.Count; i++)
            if (cb.Items[i] is ComboBoxItem { Tag: string k } && k == current) { cb.SelectedIndex = i; break; }
        cb.SelectionChanged += (_, _) =>
        {
            if (cb.SelectedItem is ComboBoxItem { Tag: string k }) onSelect(k);
        };
        return cb;
    }

    private async Task ConvertAsync()
    {
        var raw = _valueText.Replace(',', '.');
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            _convertError = "Saisis un nombre valide.";
            if (_converterError != null) { _converterError.IsOpen = true; _converterError.Message = _convertError; }
            return;
        }
        _converting = true;
        _convertError = null;
        if (_converterError != null) _converterError.IsOpen = false;
        try { _result = await Api.ConvertAsync(_ctype, value, _from, _to); }
        catch (Exception ex) { _result = null; _convertError = ex.Message; if (_converterError != null) { _converterError.IsOpen = true; _converterError.Message = ex.Message; } }
        _converting = false;
        Rebuild();
    }
}
