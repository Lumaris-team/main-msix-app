using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Outils — miroir de ToolsView.swift : calculatrice (clavier + historique
/// synchronisé /api/tools/calcul-history) et convertisseur
/// (/api/tools/convert).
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
    }

    private readonly StackPanel _pickerHost;
    private StackPanel? _histPanel;

    private void RebuildPicker()
    {
        if (_pickerHost == null) return;
        _pickerHost.Children.Clear();
        _pickerHost.Children.Add(UiKit.PillPicker(new[] { "Calculatrice", "Convertisseur" }, _section, i =>
        {
            _section = i;
            RebuildPicker();
            Rebuild();
        }));
    }

    private void Rebuild()
    {
        _host.Children.Clear();
        if (_section == 0) BuildCalculator(); else BuildConverter();
    }

    // MARK: - Calculatrice

    private string _expr = "";
    private readonly List<JsonObject> _history = new();
    private readonly TextBlock _display;
    private readonly TextBlock _lastResult;

    private void BuildCalculator()
    {
        _expr = "";
        _display = new TextBlock
        {
            Text = "0", FontSize = 40, FontWeight = Microsoft.UI.Text.FontWeights.Light,
            Foreground = UiKit.PrimaryText, TextAlignment = TextAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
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
        _display.Text = _expr.Length == 0 ? "0" : _expr;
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
        vp.Children.Add(new TextBox { Header = "Valeur", Text = _valueText, Width = 200 });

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
        vp.Children.Add(resultText);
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
                System.Globalization.CultureInfo.InvariantCulture, out var value)) return;
        _converting = true;
        try { _result = await Api.ConvertAsync(_ctype, value, _from, _to); }
        catch { _result = null; }
        _converting = false;
        Rebuild();
    }
}
