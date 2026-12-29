using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Lumaris.Services;

namespace Lumaris.Views;

/// Intelligence IA — miroir de AIView.swift : catégories + modèles,
/// bulles de chat, historique des conversations.
public sealed class AiPage : LumarisPage
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["ai"] = "IA", ["search-web"] = "Recherche web", ["reasoning"] = "Raisonnement",
        ["pictures"] = "Images", ["basic"] = "Standard",
    };
    private static readonly Dictionary<string, string> BackendCategory = new()
    {
        ["ai"] = "basic", ["search-web"] = "search_web",
        ["reasoning"] = "reasonning", ["pictures"] = "pictures",
    };

    private JsonObject _categories = new();
    private string _category = "ai";
    private string _model = "";
    private string? _conversationId;
    private JsonObject _chatPreferences = new()
    {
        ["style"] = "balanced", ["detail"] = "balanced", ["language"] = "auto",
        ["presentation"] = "structured", ["customInstructions"] = "",
    };
    private bool _sending;
    private CancellationTokenSource? _cts;

    private readonly StackPanel _messages;
    private readonly StackPanel _modelBar;
    private readonly TextBox _input;
    private readonly Button _sendBtn;
    private readonly ProgressRing _ring;
    private readonly ScrollViewer _scroll;
    private readonly InfoBar _error;

    public AiPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = _scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Intelligence IA", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });

        var histBtn = new Button { Content = "🕘", FontSize = 15, Padding = new Thickness(10, 6, 10, 6), ToolTipService.ToolTip = "Conversations" };
        histBtn.Click += async (_, _) => await ShowHistoryAsync();
        Grid.SetColumn(histBtn, 1); header.Children.Add(histBtn);

        var newBtn = new Button { Content = "＋", FontSize = 15, Padding = new Thickness(10, 6, 10, 6), ToolTipService.ToolTip = "Nouvelle conversation" };
        newBtn.Click += (_, _) => { _conversationId = null; _msgs.Clear(); RebuildMessages(); };
        Grid.SetColumn(newBtn, 2); header.Children.Add(newBtn);
        var preferencesBtn = new Button { Content = "⚙", FontSize = 15, Padding = new Thickness(10, 6, 10, 6), ToolTipService.ToolTip = "Personnaliser les réponses" };
        preferencesBtn.Click += async (_, _) => await ShowPreferencesAsync();
        Grid.SetColumn(preferencesBtn, 3); header.Children.Add(preferencesBtn);
        root.Children.Add(header);

        // Sélecteur catégorie + modèles
        _modelBar = new StackPanel { Spacing = 8 };
        root.Children.Add(_modelBar);

        _error = UiKit.ErrorBar(null); root.Children.Add(_error);

        // Messages
        _messages = new StackPanel { Spacing = 10 };
        root.Children.Add(_messages);
        RebuildMessages();

        // Barre de saisie
        var inputRow = new Grid { ColumnSpacing = 8 };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _input = new TextBox
        {
            PlaceholderText = "Message…", AcceptsReturn = true,
            MinHeight = 40, MaxHeight = 120, TextWrapping = TextWrapping.Wrap,
        };
        _input.KeyDown += (_, e) =>
        {
            var ch = e.Key == Windows.System.VirtualKey.Enter;
            if (ch && !e.Handled) { e.Handled = true; _ = SendAsync(); }
        };
        Grid.SetColumn(_input, 0); inputRow.Children.Add(_input);
        _sendBtn = new Button { Content = "➤", FontSize = 16, Width = 44, Height = 44, Padding = new Thickness(0), CornerRadius = new CornerRadius(22) };
        _sendBtn.Click += async (_, _) =>
        {
            if (_sending) _cts?.Cancel();
            else await SendAsync();
        };
        Grid.SetColumn(_sendBtn, 1); inputRow.Children.Add(_sendBtn);
        root.Children.Add(inputRow);

        _ring = new ProgressRing { Width = 18, Height = 18, IsActive = true, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left };
        root.Children.Add(_ring);

        Loaded += async (_, _) => await LoadCategoriesAsync();
    }

    // MARK: - Données

    private List<string> CategoryNames =>
        _categories["categorizedModels"] is JsonObject cats
            ? cats.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList()
            : new List<string>();

    private List<(string Name, string Id)> ModelsForCategory()
    {
        if (_categories["categorizedModels"] is not JsonObject cats || !cats.ContainsKey(_category))
            return new List<(string, string)>();
        return J.Objects(cats[_category])
            .Select(m =>
            {
                var name = J.Str(m, "name"); var id = J.Str(m, "id");
                return name.Length == 0 ? ((string, string)?)null : (name, id.Length == 0 ? name : id);
            })
            .Where(x => x != null).Select(x => x!.Value).ToList();
    }

    private string EffectiveModel()
    {
        if (_model.Length > 0) return _model;
        var first = ModelsForCategory().FirstOrDefault();
        return first.Id ?? "";
    }

    private async Task SaveSelectionAsync()
    {
        try
        {
            await Api.SaveWorkspacePrefAsync("app.ai.chat.selected", new JsonObject
            {
                ["category"] = _category, ["model"] = EffectiveModel(),
            });
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private async Task ShowPreferencesAsync()
    {
        static ComboBox Picker(string title, (string Key, string Label)[] options, string value)
        {
            var picker = new ComboBox { Header = title, HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var (key, label) in options) picker.Items.Add(new ComboBoxItem { Content = label, Tag = key });
            picker.SelectedIndex = Math.Max(0, Array.FindIndex(options, option => option.Key == value));
            return picker;
        }

        static string Picked(ComboBox picker) => (picker.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        var style = Picker("Style", new[] { ("balanced", "Adapté à la question"), ("tutor", "Pédagogique"), ("step_by_step", "Pas à pas"), ("concise", "Synthétique"), ("rigorous", "Rigoureux") }, J.Str(_chatPreferences, "style"));
        var detail = Picker("Niveau de détail", new[] { ("balanced", "Équilibré"), ("short", "Court"), ("detailed", "Développé") }, J.Str(_chatPreferences, "detail"));
        var language = Picker("Langue", new[] { ("auto", "Suivre mon message"), ("fr", "Français"), ("en", "English") }, J.Str(_chatPreferences, "language"));
        var presentation = Picker("Format", new[] { ("structured", "Structuré · format Lumaris"), ("simple", "Épuré") }, J.Str(_chatPreferences, "presentation"));
        var instructions = new TextBox { Header = "Consignes personnelles", Text = J.Str(_chatPreferences, "customInstructions"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 96, MaxLength = 1600 };
        var error = UiKit.ErrorBar(null);
        var form = new StackPanel { Spacing = 10, MinWidth = 440, Children = { style, detail, language, presentation, instructions, error } };
        var dialog = new ContentDialog { Title = "Préférences IA", Content = new ScrollViewer { Content = form, MaxHeight = 560 }, PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true; error.IsOpen = false;
            var settings = new JsonObject
            {
                ["style"] = Picked(style), ["detail"] = Picked(detail),
                ["language"] = Picked(language), ["presentation"] = Picked(presentation),
                ["customInstructions"] = instructions.Text.Trim(),
            };
            try
            {
                await Api.SaveWorkspacePrefAsync("app.ai.chat", settings);
                _chatPreferences = settings; dialog.Hide();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dialog.ShowAsync();
    }

    private async Task LoadCategoriesAsync()
    {
        try { _categories = await Api.AiCategoriesAsync(); }
        catch { _categories = new JsonObject(); }
        try
        {
            var prefs = await Api.WorkspacePrefsAsync();
            if (prefs["app.ai.chat"] is JsonObject entry && entry["value"] is JsonObject saved)
                _chatPreferences = (JsonObject)saved.DeepClone();
            if (prefs["app.ai.chat.selected"] is JsonObject selected && selected["value"] is JsonObject selection)
            {
                var category = J.Str(selection, "category"); var model = J.Str(selection, "model");
                if (CategoryNames.Contains(category)) _category = category;
                if (ModelsForCategory().Any(m => m.Id == model)) _model = model;
            }
        }
        catch { }
        if (CategoryNames.Count > 0 && !CategoryNames.Contains(_category))
            _category = CategoryNames[0];
        RebuildModelBar();
    }

    private void RebuildModelBar()
    {
        _modelBar.Children.Clear();
        var names = CategoryNames;
        if (names.Count == 0) return;

        var catRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        catRow.Children.Add(new TextBlock { Text = "Catégorie", FontSize = 12, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
        foreach (var c in names)
        {
            var key = c;
            var sel = c == _category;
            var btn = new Button
            {
                Content = Labels.TryGetValue(c, out var l) ? l : c,
                Padding = new Thickness(12, 5, 12, 5), CornerRadius = new CornerRadius(14), FontSize = 12,
                Background = sel ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = sel ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            };
            btn.Click += async (_, _) => { _category = key; _model = ""; RebuildModelBar(); await SaveSelectionAsync(); };
            catRow.Children.Add(btn);
        }
        _modelBar.Children.Add(catRow);

        var models = ModelsForCategory();
        if (models.Count > 0)
        {
            var modelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (name, id) in models)
            {
                var mid = id;
                var effective = EffectiveModel();
                var sel = mid == effective;
                var btn = new Button
                {
                    Content = name, Padding = new Thickness(12, 5, 12, 5), CornerRadius = new CornerRadius(14), FontSize = 11,
                    Background = sel ? UiKit.AccentStrong : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                    Foreground = sel ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
                    MaxWidth = 200,
                };
                btn.Click += async (_, _) => { _model = mid; RebuildModelBar(); await SaveSelectionAsync(); };
                modelRow.Children.Add(btn);
            }
            _modelBar.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = modelRow });
        }
    }

    // MARK: - Bulles

    private sealed record Msg(string Role, string Text, DateTimeOffset At);
    private readonly List<Msg> _msgs = new();

    private void RebuildMessages()
    {
        _messages.Children.Clear();
        if (_msgs.Count == 0 && !_sending)
        {
            _messages.Children.Add(UiKit.EmptyState("Intelligence IA", "Pose une question — le modèle choisi te répond."));
            return;
        }
        for (var i = 0; i < _msgs.Count; i++)
            _messages.Children.Add(Bubble(_msgs[i], i));
        if (_sending)
            _messages.Children.Add(new ProgressRing { Width = 20, Height = 20, IsActive = true, HorizontalAlignment = HorizontalAlignment.Left });
        _scroll.UpdateLayout();
        _scroll.ChangeView(null, _scroll.ScrollableHeight, null, disableAnimation: true);
    }

    private UIElement Bubble(Msg m, int index)
    {
        var isUser = m.Role == "user";
        UIElement renderedMessage = isUser
            ? new TextBlock
            {
                Text = m.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Colors.White), IsTextSelectionEnabled = true,
            }
            : RenderAssistantBody(m.Text);
        var card = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 10),
            Background = isUser ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
            MaxWidth = 560,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = renderedMessage,
        };
        UIElement body = card;
        if (isUser)
        {
            // Bouton « modifier » en survol — édition = troncature + renvoi.
            var wrap = new Grid();
            wrap.Children.Add(card);
            var edit = new Button
            {
                Content = "✎", FontSize = 11, Padding = new Thickness(6, 2, 6, 2),
                Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
                Foreground = UiKit.SecondaryText,
                Visibility = _sending ? Visibility.Collapsed : Visibility.Visible,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 2, 0),
            };
            var idx = index;
            edit.Click += async (_, _) => await EditMessageAsync(idx);
            wrap.Children.Add(edit);
            body = wrap;
        }
        var col = new StackPanel
        {
            Orientation = Orientation.Vertical, Spacing = 2,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
        col.Children.Add(body);
        if (!isUser)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
            var copy = new Button { Content = "Copier la réponse", FontSize = 11, Padding = new Thickness(9, 4, 9, 4), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Foreground = UiKit.SecondaryText };
            copy.Click += (_, _) => CopyText(m.Text);
            actions.Children.Add(copy);
            foreach (var block in ExplicitBlocks(m.Text))
            {
                var blockText = block.Text;
                var blockCopy = new Button { Content = $"Copier {block.Label}", FontSize = 11, Padding = new Thickness(9, 4, 9, 4), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Foreground = UiKit.Accent };
                blockCopy.Click += (_, _) => CopyText(blockText);
                actions.Children.Add(blockCopy);
            }
            col.Children.Add(actions);
        }
        if (m.At != DateTimeOffset.MinValue)
            col.Children.Add(new TextBlock
            {
                Text = m.At.ToLocalTime().ToString("HH:mm"),
                FontSize = 10, Foreground = UiKit.SecondaryText,
                Margin = new Thickness(4, 0, 4, 0),
            });
        return col;
    }

    /// Affiche le Markdown courant du contrat Lumaris sans interpréter de HTML.
    /// Les blocs de code gardent leur police monospace et leur bouton Copier.
    private static UIElement RenderAssistantBody(string text)
    {
        var content = new StackPanel { Spacing = 8, MaxWidth = 530 };
        var matches = System.Text.RegularExpressions.Regex.Matches(
            text, @"```([^\r\n`]*)\r?\n([\s\S]*?)```",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var offset = 0;
        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            if (match.Index > offset) AppendMarkdown(content, text[offset..match.Index]);
            var language = match.Groups[1].Value.Trim();
            var code = match.Groups[2].Value.TrimEnd('\r', '\n');
            var codePanel = new StackPanel { Spacing = 4 };
            if (language.Length > 0)
                codePanel.Children.Add(new TextBlock { Text = language, FontSize = 10, Foreground = UiKit.Accent });
            codePanel.Children.Add(new TextBox
            {
                Text = code, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily("Consolas"), FontSize = 12, MinHeight = 38, MaxHeight = 320,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                IsTextPredictionEnabled = false,
            });
            var codeCard = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(9),
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00)),
                Child = codePanel,
            };
            content.Children.Add(codeCard);
            offset = match.Index + match.Length;
        }
        if (offset < text.Length || content.Children.Count == 0) AppendMarkdown(content, text[offset..]);
        return content;
    }

    private static void AppendMarkdown(StackPanel target, string source)
    {
        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();
        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            target.Children.Add(InlineText(string.Join(" ", paragraph).Trim()));
            paragraph.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Length == 0) { FlushParagraph(); continue; }
            if (line.Trim() == "---" || line.Trim() == "***")
            {
                FlushParagraph();
                target.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 3, 0, 3) });
                continue;
            }
            if (line.Contains('|') && i + 1 < lines.Length && IsTableSeparator(lines[i + 1]))
            {
                FlushParagraph();
                var tableLines = new List<string> { line };
                i++;
                while (i + 1 < lines.Length && lines[i + 1].Contains('|') && lines[i + 1].Trim().Length > 0)
                    tableLines.Add(lines[++i]);
                target.Children.Add(RenderTable(tableLines));
                continue;
            }
            if (line.StartsWith("### ", StringComparison.Ordinal) || line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal))
            {
                FlushParagraph();
                var level = line.StartsWith("### ", StringComparison.Ordinal) ? 3 : line.StartsWith("## ", StringComparison.Ordinal) ? 2 : 1;
                var heading = line[(level + 1)..].Trim();
                target.Children.Add(InlineText(heading, level == 1 ? 19 : level == 2 ? 16 : 14, heading: true));
                continue;
            }
            if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                FlushParagraph();
                var quote = new Border
                {
                    BorderBrush = UiKit.Accent, BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 2, 4, 2), Margin = new Thickness(2, 1, 0, 1),
                    Child = InlineText(line[2..], italic: true),
                };
                target.Children.Add(quote);
                continue;
            }
            var unordered = System.Text.RegularExpressions.Regex.Match(line, @"^\s*[-*+]\s+(.*)$");
            var ordered = System.Text.RegularExpressions.Regex.Match(line, @"^\s*(\d{1,3})[.)]\s+(.*)$");
            if (unordered.Success || ordered.Success)
            {
                FlushParagraph();
                var marker = unordered.Success ? "•" : ordered.Groups[1].Value + ".";
                var itemText = unordered.Success ? unordered.Groups[1].Value : ordered.Groups[2].Value;
                var row = new Grid { ColumnSpacing = 8, Margin = new Thickness(3, 0, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new TextBlock { Text = marker, Foreground = UiKit.Accent, FontSize = 13 });
                var item = InlineText(itemText); Grid.SetColumn(item, 1); row.Children.Add(item);
                target.Children.Add(row);
                continue;
            }
            paragraph.Add(line.Trim());
        }
        FlushParagraph();
    }

    private static bool IsTableSeparator(string line) =>
        line.Contains('|') && System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*\|?\s*:?-{2,}:?\s*(?:\|\s*:?-{2,}:?\s*)+\|?\s*$");

    private static UIElement RenderTable(IReadOnlyList<string> lines)
    {
        static string[] Cells(string row) => row.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();
        var rows = lines.Select(Cells).ToArray();
        var columns = Math.Clamp(rows.Max(row => row.Length), 1, 12);
        var grid = new Grid { MinWidth = Math.Min(760, columns * 118), ColumnSpacing = 1, RowSpacing = 1 };
        for (var column = 0; column < columns; column++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var _ in rows) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var r = 0; r < rows.Length; r++)
        for (var c = 0; c < columns; c++)
        {
            var cellText = c < rows[r].Length ? rows[r][c] : "";
            var cell = new Border
            {
                Padding = new Thickness(7, 5, 7, 5),
                Background = r == 0 ? new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0xD4, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                Child = InlineText(cellText, fontSize: 11, heading: r == 0),
            };
            Grid.SetRow(cell, r); Grid.SetColumn(cell, c); grid.Children.Add(cell);
        }
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = grid,
        };
    }

    private static TextBlock InlineText(string text, double fontSize = 13, bool heading = false, bool italic = false)
    {
        var block = new TextBlock
        {
            FontSize = fontSize, TextWrapping = TextWrapping.Wrap,
            Foreground = UiKit.PrimaryText, IsTextSelectionEnabled = true,
            FontWeight = heading ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            FontStyle = italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
        };
        var matches = System.Text.RegularExpressions.Regex.Matches(text, @"(\*\*[^*]+\*\*|__.+?__|`[^`]+`|\*[^*]+\*|_[^_]+_)");
        var offset = 0;
        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            if (match.Index > offset) block.Inlines.Add(new Run { Text = text[offset..match.Index] });
            var value = match.Value;
            if (value.StartsWith("**", StringComparison.Ordinal) || value.StartsWith("__", StringComparison.Ordinal))
            {
                var bold = new Bold(); bold.Inlines.Add(new Run { Text = value[2..^2] }); block.Inlines.Add(bold);
            }
            else if (value.StartsWith('`'))
            {
                block.Inlines.Add(new Run { Text = value[1..^1], FontFamily = new FontFamily("Consolas"), Foreground = UiKit.Accent });
            }
            else
            {
                var em = new Italic(); em.Inlines.Add(new Run { Text = value[1..^1] }); block.Inlines.Add(em);
            }
            offset = match.Index + match.Length;
        }
        if (offset < text.Length) block.Inlines.Add(new Run { Text = text[offset..] });
        if (matches.Count == 0) block.Text = text;
        return block;
    }

    private static void CopyText(string text)
    {
        var data = new DataPackage();
        data.SetText(text);
        Clipboard.SetContent(data);
        Clipboard.Flush();
    }

    /// Les blocs clôturés par ``` sont des unités explicites proposées par l'IA;
    /// chaque bloc a son propre bouton de copie sans recopier la réponse entière.
    private static IEnumerable<(string Label, string Text)> ExplicitBlocks(string text)
    {
        var matches = System.Text.RegularExpressions.Regex.Matches(text, "```([^\\r\\n`]*)\\r?\\n([\\s\\S]*?)```", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var index = 0;
        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            var language = match.Groups[1].Value.Trim();
            var label = language.Length > 0 ? $"le bloc {language}" : $"le bloc {++index}";
            var value = match.Groups[2].Value.Trim();
            if (value.Length > 0) yield return (label, value);
        }
    }

    /// Modifier un prompt : tronque la conversation à partir de ce message
    /// (serveur) puis renvoie le texte édité.
    private async Task EditMessageAsync(int index)
    {
        if (_sending || index < 0 || index >= _msgs.Count || _msgs[index].Role != "user") return;
        var original = _msgs[index].Text;
        var box = new TextBox
        {
            Text = original, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MinHeight = 90, MaxHeight = 220,
        };
        var dlg = new ContentDialog
        {
            Title = "Modifier le message", XamlRoot = XamlRoot, MinWidth = 380,
            PrimaryButtonText = "Envoyer", CloseButtonText = "Annuler",
            Content = box,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        var newText = box.Text.Trim();
        if (newText.Length == 0 || newText == original) return;
        if (_conversationId != null)
        {
            try { await Api.AiTruncateConversationAsync(_conversationId, "user", original); }
            catch { /* best-effort */ }
        }
        _msgs.RemoveRange(index, _msgs.Count - index);
        _input.Text = newText;
        await SendAsync();
    }

    private async Task SendAsync()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0 || _sending) return;
        _input.Text = "";
        _sending = true;
        _error.IsOpen = false;
        _cts = new CancellationTokenSource();
        _sendBtn.Content = "■";
        _msgs.Add(new Msg("user", text, DateTimeOffset.Now));
        RebuildMessages();
        _ring.Visibility = Visibility.Visible;
        try
        {
            var cat = BackendCategory.TryGetValue(_category, out var bc) ? bc : _category;
            var reply = await Api.AiChatAsync(text, EffectiveModel(), cat, _conversationId, (JsonObject)_chatPreferences.DeepClone(), _cts.Token);
            if (reply.ConversationId != null) _conversationId = reply.ConversationId;
            _msgs.Add(new Msg("assistant", reply.Text.Length == 0 ? "(réponse vide)" : reply.Text, DateTimeOffset.Now));
        }
        catch (OperationCanceledException)
        {
            // Stop demandé : tronque l'échange côté serveur et retire le
            // message optimiste, comme sur le site.
            var cid = _conversationId;
            var lastUser = _msgs.FindLastIndex(m => m.Role == "user");
            if (cid != null && lastUser >= 0)
            {
                try { await Api.AiTruncateConversationAsync(cid, "user", _msgs[lastUser].Text); }
                catch { /* best-effort */ }
                _msgs.RemoveRange(lastUser, _msgs.Count - lastUser);
            }
            _input.Text = text;
            _msgs.Add(new Msg("assistant", "Interrompu.", DateTimeOffset.Now));
        }
        catch (Exception ex)
        {
            _error.IsOpen = true; _error.Message = ex.Message;
            _msgs.Add(new Msg("assistant", $"⚠️ {ex.Message}", DateTimeOffset.Now));
        }
        finally
        {
            _sending = false;
            _cts?.Dispose(); _cts = null;
            _sendBtn.Content = "➤";
            _ring.Visibility = Visibility.Collapsed;
            RebuildMessages();
        }
    }

    // MARK: - Historique

    private async Task ShowHistoryAsync()
    {
        ContentDialog? dlg = null;
        var root = new StackPanel { Spacing = 8 };

        var convOffset = 0;
        var convHasMore = false;
        Button? moreBtn = null;

        async Task RefreshAsync(bool append = false)
        {
            List<JsonObject> convs;
            try
            {
                var page = await Api.AiConversationsAsync(append ? convOffset : 0);
                convs = page.Items;
                convHasMore = page.HasMore && convs.Count > 0;
            }
            catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; return; }

            if (moreBtn != null) { root.Children.Remove(moreBtn); moreBtn = null; }
            if (!append) { root.Children.Clear(); convOffset = 0; }
            convOffset += convs.Count;
            if (convs.Count == 0)
            {
                root.Children.Add(UiKit.EmptyState("Aucune conversation", "Tes échanges IA apparaîtront ici."));
                return;
            }
            foreach (var c in convs)
            {
                var id = J.Str(c, "id"); if (id.Length == 0) id = J.Str(c, "conversationId");
                var name = J.Str(c, "name") is { Length: > 0 } n ? n : J.Str(c, "title") is { Length: > 0 } t ? t : id;
                var card = UiKit.Card(10);
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var body = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                body.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText, TextTrimming = TextTrimming.CharacterEllipsis });
                var d = J.Date(c, "updatedAt") ?? J.Date(c, "createdAt");
                if (d.HasValue) body.Children.Add(new TextBlock { Text = J.FmtDate(d), FontSize = 11, Foreground = UiKit.SecondaryText });
                Grid.SetColumn(body, 0); grid.Children.Add(body);
                var cid = id;
                var del = new Button { Content = "🗑", FontSize = 12, Padding = new Thickness(8, 4, 8, 4), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0) };
                del.Click += async (_, e) =>
                {
                    e.Handled = true;
                    try { await Api.AiConversationDeleteAsync(cid); await RefreshAsync(); }
                    catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
                };
                Grid.SetColumn(del, 1); grid.Children.Add(del);
                UiKit.SetCardContent(card, grid);
                card.PointerPressed += async (_, _) =>
                {
                    dlg?.Hide();
                    await LoadConversationAsync(cid);
                };
                root.Children.Add(card);
            }
            if (convHasMore)
            {
                moreBtn = new Button
                {
                    Content = "Voir plus", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center,
                    Padding = new Thickness(12, 6, 12, 6),
                    Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
                    Foreground = UiKit.SecondaryText,
                };
                moreBtn.Click += async (_, _) => await RefreshAsync(append: true);
                root.Children.Add(moreBtn);
            }
        }

        await RefreshAsync();
        dlg = new ContentDialog
        {
            Title = "Conversations", CloseButtonText = "Fermer",
            XamlRoot = XamlRoot, MinWidth = 420,
            Content = new ScrollViewer { Content = root, MaxHeight = 480 },
        };
        await dlg.ShowAsync();
    }

    private async Task LoadConversationAsync(string id)
    {
        try
        {
            var msgs = await Api.AiConversationAsync(id);
            _msgs.Clear();
            foreach (var m in msgs)
            {
                var role = J.Str(m, "role");
                if (role is not ("user" or "assistant")) continue;
                var text = J.Str(m, "content") is { Length: > 0 } c ? c
                    : J.Str(m, "text") is { Length: > 0 } t ? t
                    : J.Str(m, "message");
                if (text.Length > 0)
            {
                var at = DateTimeOffset.TryParse(J.Str(m, "timestamp"), out var ts) ? ts : DateTimeOffset.MinValue;
                _msgs.Add(new Msg(role, text, at));
            }
            }
            _conversationId = id;
            RebuildMessages();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }
}
