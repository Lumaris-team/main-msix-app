using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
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
        header.Children.Add(new TextBlock { Text = "Intelligence IA", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });

        var histBtn = new Button { Content = "🕘", FontSize = 15, Padding = new Thickness(10, 6, 10, 6), ToolTipService.ToolTip = "Conversations" };
        histBtn.Click += async (_, _) => await ShowHistoryAsync();
        Grid.SetColumn(histBtn, 1); header.Children.Add(histBtn);

        var newBtn = new Button { Content = "＋", FontSize = 15, Padding = new Thickness(10, 6, 10, 6), ToolTipService.ToolTip = "Nouvelle conversation" };
        newBtn.Click += (_, _) => { _conversationId = null; _msgs.Clear(); RebuildMessages(); };
        Grid.SetColumn(newBtn, 2); header.Children.Add(newBtn);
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

    private async Task LoadCategoriesAsync()
    {
        try { _categories = await Api.AiCategoriesAsync(); }
        catch { _categories = new JsonObject(); }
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
            btn.Click += (_, _) => { _category = key; RebuildModelBar(); };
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
                btn.Click += (_, _) => { _model = mid; RebuildModelBar(); };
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
        var card = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 10),
            Background = isUser ? UiKit.Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
            MaxWidth = 560,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = m.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = isUser ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText,
            },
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
        if (m.At != DateTimeOffset.MinValue)
            col.Children.Add(new TextBlock
            {
                Text = m.At.ToLocalTime().ToString("HH:mm"),
                FontSize = 10, Foreground = UiKit.SecondaryText,
                Margin = new Thickness(4, 0, 4, 0),
            });
        return col;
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
            var reply = await Api.AiChatAsync(text, EffectiveModel(), cat, _conversationId, _cts.Token);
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
                del.Click += async (_, _) =>
                {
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
