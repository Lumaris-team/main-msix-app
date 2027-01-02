using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Globalization;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechRecognition;
using Windows.Media.SpeechSynthesis;
using Lumaris.Services;

namespace Lumaris.Views;

/// Assistant Luma pour Windows : une conversation unique, voix Windows,
/// réponses courtes, historique synchronisé et confirmation séparée des actions.
public sealed class LumaPage : LumarisPage
{
    private sealed record Message(string Role, string Text);
    private sealed record PendingAction(string Id, string Summary, JsonObject Changes, string ConfirmationMode);

    private readonly StackPanel _messages = new() { Spacing = 9 };
    private readonly TextBox _input = new() { PlaceholderText = "Parler à Luma…", AcceptsReturn = true, MinHeight = 42, MaxHeight = 120, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Text = "Luma est prête", FontSize = 12, Foreground = UiKit.SecondaryText };
    private readonly TextBlock _replyText = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = UiKit.PrimaryText };
    private readonly Border _replyBubble = new() { Visibility = Visibility.Collapsed, Opacity = 0, Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x36, 0xD4, 0xD7, 0xFF)), MaxWidth = 540, HorizontalAlignment = HorizontalAlignment.Center };
    private Storyboard? _replyFade;
    private readonly Button _send = new() { Content = "Envoyer", MinWidth = 82 };
    private readonly Button _listen = new() { Content = "Parler", MinWidth = 82 };
    private readonly Button _lock = new() { Content = "Écoute seule : non" };
    private readonly Button _mute = new() { Content = "Voix : active" };
    private readonly Button _writePolicy = new() { Content = "Écriture" };
    private readonly Button _initiativeButton = new() { Content = "Initiative" };
    private readonly Button _conversations = new() { Content = "Discussions" };
    private readonly Button _lastMessage = new() { Content = "Dernier message" };
    private readonly ProgressRing _busyRing = new() { Width = 18, Height = 18, IsActive = true, Visibility = Visibility.Collapsed };
    private readonly Canvas _galaxy = new() { Width = 320, Height = 220, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Ellipse> _particles = new();
    private readonly DispatcherTimer _orbitTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly ScrollViewer _messageScroll;
    private readonly InfoBar _error = UiKit.ErrorBar(null);
    private readonly List<Message> _history = new();
    private double _angle;
    private double _voicePulse;
    private double _voicePulseTarget;
    private bool _voiceMode = true;
    private bool _listenOnly;
    private bool _muted;
    private string _palette = "aurora";
    private string _writePolicyValue = "confirm_written";
    private string _initiative = "balanced";
    private string? _conversationId;
    private string _conversationName = "Luma";
    private readonly List<JsonObject> _conversationsList = new();
    private readonly bool _parentReadOnly;
    private readonly Action? _onExit;
    private bool _busy;
    private bool _isActive;
    private PendingAction? _pending;
    private MediaPlayer? _player;
    private TaskCompletionSource<bool>? _speechCompleted;
    private CancellationTokenSource? _speechCancellation;

    public LumaPage(bool parentReadOnly = false, Action? onExit = null)
    {
        _parentReadOnly = parentReadOnly;
        _onExit = onExit;
        if (_parentReadOnly) _writePolicyValue = "read_only";
        var root = new Grid { Margin = new Thickness(16, 8, 16, 14), RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        var head = new Grid { ColumnSpacing = 10 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = new StackPanel { Spacing = 2 };
        heading.Children.Add(new TextBlock { Text = "Luma", FontSize = 26, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        if (_parentReadOnly) heading.Children.Add(new TextBlock { Text = "Lecture seule · Sans historique", FontSize = 12, Foreground = UiKit.SecondaryText });
        heading.Children.Add(_status);
        head.Children.Add(heading);
        if (_parentReadOnly)
        {
            var back = new Button { Content = "← Retour" };
            back.Click += (_, _) => _onExit?.Invoke();
            Grid.SetColumn(back, 1); head.Children.Add(back);
            _mute.Click += (_, _) =>
            {
                _muted = !_muted;
                if (_muted) StopSpeech();
                UpdateControls();
            };
            Grid.SetColumn(_mute, 2); head.Children.Add(_mute);
        }
        else
        {
        _lock.Click += (_, _) => { _listenOnly = !_listenOnly; UpdateControls(); };
        Grid.SetColumn(_lock, 1); head.Children.Add(_lock);
        _mute.Click += async (_, _) =>
        {
            _muted = !_muted;
            if (_muted) StopSpeech();
            UpdateControls();
            try { await Api.SaveWorkspacePrefAsync("luma.voice.muted", JsonValue.Create(_muted)!); }
            catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        };
        Grid.SetColumn(_mute, 2); head.Children.Add(_mute);
        var policyMenu = new MenuFlyout();
        foreach (var (value, label) in new[] {
            ("read_only", "Lecture seule"),
            ("confirm_written", "Demander dans l’interface"),
            ("confirm_voice", "Demander oralement"),
            ("direct", "Enregistrer directement après contrôle")
        }) {
            var policyValue = value;
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) => { _writePolicyValue = policyValue; _writePolicy.Content = label; try { await Api.SaveWorkspacePrefAsync("luma.write.policy", JsonValue.Create(policyValue)!); } catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; } };
            policyMenu.Items.Add(item);
        }
        var initiativeMenu = new MenuFlyout();
        foreach (var (value, label) in new[] { ("guided", "Initiative guidée"), ("balanced", "Initiative équilibrée"), ("autonomous", "Initiative étendue") }) {
            var initiativeValue = value;
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) => { _initiative = initiativeValue; _initiativeButton.Content = label; try { await Api.SaveWorkspacePrefAsync("luma.initiative", JsonValue.Create(initiativeValue)!); } catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; } };
            initiativeMenu.Items.Add(item);
        }
        _writePolicy.Flyout = policyMenu;
        Grid.SetColumn(_writePolicy, 3); head.Children.Add(_writePolicy);
        var paletteButton = new Button { Content = "Couleurs" };
        var paletteMenu = new MenuFlyout();
        foreach (var (key, label) in new[] { ("aurora", "Aurore"), ("solar", "Solaire"), ("ocean", "Océan"), ("nebula", "Nébuleuse"), ("graphite", "Graphite") })
        {
            var paletteKey = key;
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) => await SetPaletteAsync(paletteKey);
            paletteMenu.Items.Add(item);
        }
        _initiativeButton.Flyout = initiativeMenu;
        Grid.SetColumn(_initiativeButton, 4); head.Children.Add(_initiativeButton);
        paletteButton.Flyout = paletteMenu;
        Grid.SetColumn(paletteButton, 5); head.Children.Add(paletteButton);
        _conversations.Click += async (_, _) => await ShowConversationsAsync();
        Grid.SetColumn(_conversations, 6); head.Children.Add(_conversations);
        _lastMessage.Click += async (_, _) => await ShowLastMessageAsync();
        Grid.SetColumn(_lastMessage, 7); head.Children.Add(_lastMessage);
        }
        root.Children.Add(head);

        var body = new Grid { RowSpacing = 4 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var hero = new StackPanel { Spacing = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        hero.Children.Add(new Viewbox { Child = _galaxy, Height = 230, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform });
        _replyBubble.Child = _replyText;
        _replyBubble.Background = new AcrylicBrush
        {
            BackgroundSource = AcrylicBackgroundSource.HostBackdrop,
            TintColor = Color.FromArgb(255, 24, 28, 58),
            TintOpacity = 0.58,
            FallbackColor = Color.FromArgb(238, 24, 28, 58),
        };
        hero.Children.Add(_replyBubble);
        hero.Children.Add(new TextBlock { Text = _parentReadOnly ? "Luma · consultation privée" : "Une conversation, tout Lumaris", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, HorizontalAlignment = HorizontalAlignment.Center });
        hero.Children.Add(new TextBlock { Text = _parentReadOnly ? "Cette discussion reste en mémoire pendant l’ouverture de la page, puis disparaît." : "Luma consulte les données utiles et te demande confirmation avant toute modification.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 500 });
        var heroCard = UiKit.Card(8, 18); UiKit.SetCardContent(heroCard, hero);
        body.Children.Add(heroCard);

        _messageScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _messages };
        Grid.SetRow(_messageScroll, 1); body.Children.Add(_messageScroll);
        Grid.SetRow(body, 1); root.Children.Add(body);

        var composer = new StackPanel { Spacing = 7 };
        composer.Children.Add(_error);
        var inputRow = new Grid { ColumnSpacing = 8 };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inputRow.Children.Add(_input);
        _send.Click += async (_, _) => await SendAsync(_input.Text, fromVoice: false);
        Grid.SetColumn(_send, 1); inputRow.Children.Add(_send);
        _listen.Click += async (_, _) => await ListenAsync();
        Grid.SetColumn(_listen, 2); inputRow.Children.Add(_listen);
        var switchMode = new Button { Content = "Chat" };
        switchMode.Click += (_, _) =>
        {
            _voiceMode = !_voiceMode;
            switchMode.Content = _voiceMode ? "Chat" : "Vocal";
            _input.PlaceholderText = _voiceMode ? "Parler à Luma…" : "Écrire à Luma…";
            FadeReply();
            RebuildMessages();
            UpdateGalaxy();
        };
        Grid.SetColumn(switchMode, 3); inputRow.Children.Add(switchMode);
        composer.Children.Add(inputRow);
        var toolsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolsRow.Children.Add(_busyRing);
        toolsRow.Children.Add(new TextBlock { Text = "Voix française de Windows · lecture locale sur cet appareil.", FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        if (!_parentReadOnly)
        {
            var reset = new Button { Content = "Effacer la conversation", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };
            reset.Click += async (_, _) => await ResetAsync();
            toolsRow.Children.Add(reset);
        }
        composer.Children.Add(toolsRow);
        Grid.SetRow(composer, 2); root.Children.Add(composer);

        CreateGalaxy();
        _orbitTimer.Tick += (_, _) =>
        {
            _voicePulse += (_voicePulseTarget - _voicePulse) * 0.16;
            _voicePulseTarget *= 0.92;
            _angle += (_busy ? 0.055 : _listenOnly ? 0.014 : 0.009) + _voicePulse * 0.009;
            UpdateGalaxy();
        };
        _orbitTimer.Start();
        UpdateControls();
        Loaded += async (_, _) => { _isActive = true; _orbitTimer.Start(); await LoadHistoryAsync(); };
        Unloaded += (_, _) => { _isActive = false; StopSpeech(); _orbitTimer.Stop(); };
    }

    private void CreateGalaxy()
    {
        _galaxy.Children.Clear(); _particles.Clear();
        var palette = PaletteColors();
        for (var i = 0; i < 68; i++)
        {
            var dot = new Ellipse
            {
                Width = i % 9 == 0 ? 5 : 2.4, Height = i % 9 == 0 ? 5 : 2.4,
                Fill = new SolidColorBrush(palette[i % palette.Length]), Opacity = 0.48 + ((i * 13) % 50) / 100.0,
            };
            _particles.Add(dot); _galaxy.Children.Add(dot);
        }
        UpdateGalaxy();
    }

    private void UpdateGalaxy()
    {
        var palette = PaletteColors();
        for (var i = 0; i < _particles.Count; i++)
        {
            var phase = i * Math.PI * 2 / _particles.Count + _angle;
            var twist = Math.Sin(phase * 0.5) * 0.34;
            var radius = 114 + 7 * Math.Sin(phase * 3) + _voicePulse * 2.2;
            var x = 160 + Math.Cos(phase) * radius;
            var y = 110 + Math.Sin(phase + twist) * 66;
            Canvas.SetLeft(_particles[i], x - _particles[i].Width / 2);
            Canvas.SetTop(_particles[i], y - _particles[i].Height / 2);
            if (_particles[i].Fill is SolidColorBrush brush) brush.Color = palette[i % 4];
        }
    }

    private Color[] PaletteColors() => _palette switch
    {
        "solar" => new[] { Color.FromArgb(255, 0xFF, 0xD0, 0x5A), Color.FromArgb(255, 0xFF, 0x89, 0x50), Color.FromArgb(255, 0xFF, 0x59, 0x7A), Color.FromArgb(255, 0xFF, 0xE8, 0x9A) },
        "ocean" => new[] { Color.FromArgb(255, 0x5F, 0xE8, 0xFF), Color.FromArgb(255, 0x38, 0xB6, 0xFF), Color.FromArgb(255, 0x47, 0x8B, 0xE8), Color.FromArgb(255, 0x7C, 0xF4, 0xD2) },
        "nebula" => new[] { Color.FromArgb(255, 0xDC, 0x8C, 0xFF), Color.FromArgb(255, 0xA8, 0x79, 0xFF), Color.FromArgb(255, 0xF2, 0x78, 0xC8), Color.FromArgb(255, 0x7B, 0xAA, 0xFF) },
        "graphite" => new[] { Color.FromArgb(255, 0xE8, 0xF0, 0xFA), Color.FromArgb(255, 0xB3, 0xC0, 0xD2), Color.FromArgb(255, 0x76, 0xA8, 0xFF), Color.FromArgb(255, 0xC9, 0xD5, 0xE6) },
        _ => new[] { Color.FromArgb(255, 0x66, 0xE6, 0xFF), Color.FromArgb(255, 0x4C, 0x94, 0xFF), Color.FromArgb(255, 0xB9, 0x7C, 0xFF), Color.FromArgb(255, 0xF5, 0x77, 0xD6) },
    };

    private async Task SetPaletteAsync(string palette)
    {
        _palette = palette;
        UpdateGalaxy();
        try { await Api.SaveWorkspacePrefAsync("luma.appearance", JsonValue.Create(palette)!); }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private void ShowReply(string text, bool show)
    {
        if (!show) { FadeReply(); return; }
        _replyFade?.Stop();
        _replyFade = null;
        _replyText.Text = text;
        _replyBubble.Visibility = Visibility.Visible;
        _replyBubble.Opacity = 1;
    }

    private void FadeReply()
    {
        if (_replyBubble.Visibility != Visibility.Visible) return;
        _replyFade?.Stop();
        var storyboard = new Storyboard();
        var opacity = new DoubleAnimation { To = 0, Duration = new Duration(TimeSpan.FromMilliseconds(360)) };
        Storyboard.SetTarget(opacity, _replyBubble);
        Storyboard.SetTargetProperty(opacity, "Opacity");
        storyboard.Children.Add(opacity);
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_replyFade, storyboard)) return;
            _replyBubble.Visibility = Visibility.Collapsed;
            _replyText.Text = "";
            _replyFade = null;
        };
        _replyFade = storyboard;
        storyboard.Begin();
    }

    private async Task LoadHistoryAsync()
    {
        if (_parentReadOnly)
        {
            _history.Clear();
            _conversationId = null;
            _conversationName = "Luma";
            _writePolicyValue = "read_only";
            UpdateControls(); UpdateGalaxy(); RebuildMessages();
            return;
        }
        try
        {
            var conversations = await Api.LumaConversationsAsync();
            _conversationsList.Clear(); _conversationsList.AddRange(conversations.Take(10));
            var latest = _conversationsList.FirstOrDefault();
            List<JsonObject> rows;
            if (latest != null && DateTimeOffset.TryParse(First(latest, "lastMessageAt", "lastPromptDate"), out var stamp) && DateTimeOffset.UtcNow - stamp >= TimeSpan.Zero && DateTimeOffset.UtcNow - stamp <= TimeSpan.FromHours(5))
            {
                _conversationId = First(latest, "id");
                rows = await Api.LumaConversationAsync(_conversationId);
            }
            else rows = _conversationsList.Count == 0 ? await Api.LumaHistoryAsync() : new List<JsonObject>();
            try
            {
                var preferences = await Api.WorkspacePrefsAsync();
                if (preferences["luma.appearance"] is JsonObject paletteEntry && paletteEntry["value"] is JsonValue paletteValue && paletteValue.TryGetValue<string>(out var savedPalette) && savedPalette is "aurora" or "solar" or "ocean" or "nebula" or "graphite")
                    _palette = savedPalette;
                if (preferences["luma.voice.muted"] is JsonObject muteEntry && muteEntry["value"] is JsonValue muteValue && muteValue.TryGetValue<bool>(out var savedMute)) _muted = savedMute;
                if (preferences["luma.write.policy"] is JsonObject policyEntry && policyEntry["value"] is JsonValue policyValue && policyValue.TryGetValue<string>(out var savedPolicy) && savedPolicy is "read_only" or "confirm_written" or "confirm_voice" or "direct") { _writePolicyValue = savedPolicy; _writePolicy.Content = savedPolicy switch { "read_only" => "Lecture seule", "confirm_voice" => "Confirmation orale", "direct" => "Écriture directe", _ => "Écriture" }; }
                if (preferences["luma.initiative"] is JsonObject initiativeEntry && initiativeEntry["value"] is JsonValue initiativeValue && initiativeValue.TryGetValue<string>(out var savedInitiative) && savedInitiative is "guided" or "balanced" or "autonomous") { _initiative = savedInitiative; _initiativeButton.Content = savedInitiative switch { "guided" => "Initiative : guidée", "autonomous" => "Initiative : étendue", _ => "Initiative : équilibrée" }; }
            }
            catch { }
            UpdateControls(); UpdateGalaxy();
            _history.Clear();
            foreach (var row in rows)
            {
                if (row["show"] is JsonValue showValue && showValue.TryGetValue<bool>(out var shouldShow) && !shouldShow) continue;
                var role = J.Str(row, "role");
                var text = First(row, "text", "content", "message");
                if ((role is "user" or "assistant") && text.Length > 0) _history.Add(new Message(role, text));
            }
            if (_voiceMode && _history.LastOrDefault(message => message.Role == "assistant") is { } lastReply)
                ShowReply(lastReply.Text, true);
            RebuildMessages();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private async Task ShowConversationsAsync()
    {
        try
        {
            var fresh = await Api.LumaConversationsAsync();
            _conversationsList.Clear(); _conversationsList.AddRange(fresh.Take(10));
            var stack = new StackPanel { Spacing = 5, MaxWidth = 520 };
            var newButton = new Button { Content = "＋ Nouvelle discussion", HorizontalAlignment = HorizontalAlignment.Stretch };
            newButton.Click += (_, _) => { _conversationId = null; _conversationName = "Luma"; _history.Clear(); _pending = null; RebuildMessages(); };
            stack.Children.Add(newButton);
            foreach (var item in _conversationsList)
            {
                var id = First(item, "id");
                var button = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = First(item, "name") is { Length: > 0 } name ? name : "Luma", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, new TextBlock { Text = First(item, "lastMessageAt", "lastPromptDate"), FontSize = 11, Foreground = UiKit.SecondaryText } } } };
                button.Click += async (_, _) => await OpenConversationAsync(id);
                stack.Children.Add(button);
            }
            if (_conversationsList.Count == 0) stack.Children.Add(new TextBlock { Text = "Aucune discussion enregistrée.", Foreground = UiKit.SecondaryText });
            var dialog = new ContentDialog { Title = "Discussions Luma", Content = new ScrollViewer { Content = stack, MaxHeight = 420 }, CloseButtonText = "Fermer", XamlRoot = XamlRoot };
            await dialog.ShowAsync();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private async Task OpenConversationAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        try
        {
            var rows = await Api.LumaConversationAsync(id); _conversationId = id; _history.Clear();
            foreach (var row in rows)
            {
                if (row["show"] is JsonValue show && show.TryGetValue<bool>(out var visible) && !visible) continue;
                var role = J.Str(row, "role"); var text = First(row, "text", "content");
                if ((role is "user" or "assistant") && text.Length > 0) _history.Add(new Message(role, text));
            }
            var last = _history.LastOrDefault(m => m.Role == "assistant"); if (last != null) ShowReply(last.Text, true);
            RebuildMessages();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private async Task ShowLastMessageAsync()
    {
        var last = _history.LastOrDefault(m => m.Role == "assistant");
        if (last == null)
        {
            try
            {
                var latest = (await Api.LumaConversationsAsync()).Take(10).FirstOrDefault();
                if (latest != null) await OpenConversationAsync(First(latest, "id"));
                last = _history.LastOrDefault(m => m.Role == "assistant");
            }
            catch { }
        }
        if (last == null) { _error.IsOpen = true; _error.Message = "Aucun message de Luma n’est encore disponible."; return; }
        ShowReply(last.Text, true); if (_voiceMode && !_muted) _ = SpeakAsync(last.Text);
    }

    private async Task ListenAsync()
    {
        if (_busy) return;
        FadeReply();
        var wasListenOnly = _listenOnly;
        var continueListenOnly = false;
        _listen.IsEnabled = false; _error.IsOpen = false;
        _status.Text = _listenOnly ? "Écoute seule · je n’enverrai aucune réponse" : "J’écoute · détection de fin de phrase · pause après 20 s";
        try
        {
            using var recognizer = new SpeechRecognizer(new Language("fr-FR"));
            // Windows sends the completed utterance at its native phrase
            // boundary. Initial silence is a separate hard limit: keep the
            // microphone open for the full twenty seconds when no one speaks.
            recognizer.Timeouts.EndSilenceTimeout = TimeSpan.FromSeconds(1.2);
            recognizer.Timeouts.InitialSilenceTimeout = TimeSpan.FromSeconds(20);
            recognizer.Timeouts.BabbleTimeout = TimeSpan.FromSeconds(20);
            var compiled = await recognizer.CompileConstraintsAsync();
            if (compiled.Status != SpeechRecognitionResultStatus.Success)
                throw new InvalidOperationException("La reconnaissance française n’est pas disponible. Vérifie la langue de reconnaissance vocale dans Windows.");
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            recognizer.HypothesisGenerated += (_, _) => dispatcher?.TryEnqueue(() => _voicePulseTarget = 1);
            var result = await recognizer.RecognizeAsync();
            if (!_isActive) return;
            var text = result.Status == SpeechRecognitionResultStatus.Success ? result.Text.Trim() : "";
            if (text.Length == 0) { _status.Text = "Micro en pause · 20 s sans parole"; return; }
            // A phrase captured while locked never becomes an AI request,
            // even if the user unlocks before recognition returns.
            if (wasListenOnly || _listenOnly)
            {
                _history.Add(new Message("user", text));
                _status.Text = "Écoute seule · phrase reçue, aucune réponse générée";
                RebuildMessages();
                continueListenOnly = _listenOnly;
            }
            else if (_pending?.ConfirmationMode == "confirm_voice")
            {
                var normalized = text.ToLowerInvariant();
                if (normalized.StartsWith("oui") || normalized.StartsWith("ok") || normalized.StartsWith("confirme") || normalized.StartsWith("enregistre")) await ConfirmAsync(true);
                else if (normalized.StartsWith("non") || normalized.StartsWith("annule") || normalized.StartsWith("stop")) await ConfirmAsync(false);
                else { _status.Text = "Dis oui pour enregistrer, ou non pour annuler."; continueListenOnly = true; }
            }
            else await SendAsync(text, fromVoice: true);
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; _status.Text = "L’écoute est arrêtée"; }
        finally
        {
            _listen.IsEnabled = true; UpdateControls();
            if (continueListenOnly && _listenOnly && _isActive) _ = ListenAsync();
        }
    }

    private async Task SendAsync(string text, bool fromVoice)
    {
        text = text.Trim();
        if (text.Length == 0 || _busy) return;
        if (_listenOnly)
        {
            _history.Add(new Message("user", text));
            if (!fromVoice) _input.Text = "";
            _status.Text = "Écoute seule · aucune réponse générée";
            RebuildMessages(); return;
        }
        if (!fromVoice) _input.Text = "";
        _busy = true; _error.IsOpen = false; _status.Text = "Luma réfléchit…";
        var resumeVoice = false;
        var autoConfirm = false;
        _history.Add(new Message("user", text));
        UpdateControls(); RebuildMessages();
        try
        {
            var response = await Api.LumaTurnAsync(text, _parentReadOnly ? "read_only" : _writePolicyValue, _initiative,
                _parentReadOnly ? null : _conversationId, _parentReadOnly ? null : _conversationName);
            if (!_parentReadOnly && response["conversation_id"] is JsonValue idValue && idValue.TryGetValue<string>(out var activeId)) _conversationId = activeId;
            if (!_parentReadOnly && response["conversation_name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out var activeName)) _conversationName = activeName;
            var answer = First(response, "text");
            if (answer.Length == 0) answer = "Je n’ai pas réussi à terminer cette demande.";
            foreach (var eventNode in J.AsArray(response["events"]))
            {
                var speech = First(eventNode, "text");
                if (speech.Length > 0) { _status.Text = speech; if (fromVoice && _voiceMode && !_muted) await SpeakAsync(speech); }
            }
            var showReply = response["show"] is null || J.Bool(response, "show");
            if (showReply)
            {
                _history.Add(new Message("assistant", answer));
                if (_voiceMode) ShowReply(answer, true);
            }
            else FadeReply();
            _pending = !_parentReadOnly && response["pending"] is JsonObject pending
                ? new PendingAction(J.Str(pending, "id"), J.Str(pending, "summary"), J.Dict(pending["changes"]), J.Str(pending, "confirmation_mode"))
                : null;
            RebuildMessages();
            if (fromVoice && _voiceMode && !_muted) await SpeakAsync(answer);
            autoConfirm = _pending?.ConfirmationMode == "direct";
            if (fromVoice && _voiceMode && _pending?.ConfirmationMode == "confirm_voice")
            {
                if (!_muted) await SpeakAsync("Dis oui pour enregistrer, ou non pour annuler.");
                resumeVoice = true;
            }
            else resumeVoice = fromVoice && _voiceMode && _pending == null;
            _status.Text = _pending == null ? "Luma est prête" : "Une confirmation est requise";
        }
        catch (Exception ex)
        {
            _error.IsOpen = true; _error.Message = ex.Message;
            var message = "Je n’ai pas pu accéder à cette demande. Réessaie dans un instant.";
            _history.Add(new Message("assistant", message));
            if (_voiceMode) ShowReply(message, true);
            _status.Text = "Luma est prête";
        }
        finally
        {
            _busy = false; UpdateControls(); RebuildMessages();
            if (autoConfirm && _pending != null) _ = ConfirmAsync(true);
            else if (resumeVoice && !_listenOnly && _isActive) _ = ListenAsync();
        }
    }

    private async Task SpeakAsync(string text)
    {
        StopSpeech();
        using var cancellation = new CancellationTokenSource();
        _speechCancellation = cancellation;
        TaskCompletionSource<bool>? completed = null;
        MediaPlayer? player = null;
        try
        {
            _status.Text = "Luma parle…";
            using var synthesizer = new SpeechSynthesizer { Voice = SelectFrenchVoice() };
            var synthesis = synthesizer.SynthesizeTextToStreamAsync(text);
            SpeechSynthesisStream stream;
            using (cancellation.Token.Register(() => synthesis.Cancel()))
                stream = await synthesis;
            using (stream)
            {
                cancellation.Token.ThrowIfCancellationRequested();

                player = new MediaPlayer { AudioCategory = MediaPlayerAudioCategory.Speech };
                _player = player;
                completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _speechCompleted = completed;
                player.MediaEnded += (_, _) => completed.TrySetResult(true);
                player.MediaFailed += (_, _) => completed.TrySetResult(false);
                player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
                player.Play();
                await completed.Task.WaitAsync(TimeSpan.FromSeconds(90), cancellation.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = "Lecture vocale indisponible : " + ex.Message; }
        finally
        {
            if (ReferenceEquals(_speechCancellation, cancellation))
            {
                _speechCancellation = null;
                if (ReferenceEquals(_speechCompleted, completed)) _speechCompleted = null;
                if (player != null && ReferenceEquals(_player, player)) { player.Dispose(); _player = null; }
                _status.Text = "Luma est prête";
            }
        }
    }

    private static VoiceInformation SelectFrenchVoice()
    {
        var voice = SpeechSynthesizer.AllVoices
            .Where(candidate => candidate.Language.StartsWith("fr", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(IsNaturalVoice)
            .ThenBy(candidate => candidate.Language.Equals("fr-FR", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(candidate => candidate.Gender == VoiceGender.Female ? 0 : 1)
            .ThenBy(candidate => candidate.DisplayName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        return voice ?? throw new InvalidOperationException("Aucune voix française Windows n’est installée. Ajoute une voix française dans les paramètres de langue de Windows.");
    }

    private static bool IsNaturalVoice(VoiceInformation voice)
    {
        var description = $"{voice.DisplayName} {voice.Description}";
        return description.Contains("natural", StringComparison.OrdinalIgnoreCase)
            || description.Contains("neural", StringComparison.OrdinalIgnoreCase)
            || description.Contains("premium", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ConfirmAsync(bool confirm)
    {
        if (_pending == null || _pending.Id.Length == 0 || _busy) return;
        var pending = _pending;
        _busy = true; _status.Text = confirm ? "Luma vérifie la modification…" : "Annulation…"; UpdateControls();
        try
        {
            var result = await Api.LumaConfirmAsync(pending.Id, confirm);
            var response = J.Bool(result, "confirmed") ? "C’est fait, la modification est enregistrée." : "D’accord, je n’ai rien changé.";
            if (result["show"] is null || J.Bool(result, "show"))
            {
                _history.Add(new Message("assistant", response));
                if (_voiceMode) ShowReply(response, true);
            }
            else FadeReply();
            _pending = null;
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        finally { _busy = false; _status.Text = "Luma est prête"; UpdateControls(); RebuildMessages(); }
    }

    private async Task ResetAsync()
    {
        if (_busy) return;
        var dialog = new ContentDialog { Title = "Effacer la conversation Luma ?", Content = "Cette opération efface l’historique enregistré pour Luma.", PrimaryButtonText = "Effacer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try { await Api.LumaResetAsync(_conversationId); _conversationId = null; _conversationName = "Luma"; _history.Clear(); _pending = null; _error.IsOpen = false; FadeReply(); RebuildMessages(); }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
    }

    private void RebuildMessages()
    {
        _messages.Children.Clear();
        if (_history.Count == 0)
            _messages.Children.Add(UiKit.EmptyState("Bonjour, je suis Luma", "Pose une question, ou demande-moi de retrouver et modifier une information de Lumaris."));
        var visibleHistory = _voiceMode ? _history.Where(message => message.Role != "assistant") : _history;
        foreach (var message in visibleHistory)
        {
            var isUser = message.Role == "user";
            var card = new Border
            {
                CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 9, 13, 9), MaxWidth = 680,
                HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                BorderThickness = new Thickness(1),
                BorderBrush = isUser ? new SolidColorBrush(Color.FromArgb(0x35, 0xFF, 0xFF, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x36, 0xD4, 0xD7, 0xFF)),
                Background = isUser ? UiKit.Accent : new AcrylicBrush
                {
                    BackgroundSource = AcrylicBackgroundSource.HostBackdrop,
                    TintColor = Color.FromArgb(255, 24, 28, 58),
                    TintOpacity = 0.58,
                    FallbackColor = Color.FromArgb(238, 24, 28, 58),
                },
                Child = new TextBlock { Text = message.Text, FontSize = 13, Foreground = isUser ? new SolidColorBrush(Colors.White) : UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap },
            };
            _messages.Children.Add(card);
        }
        if (_pending != null) _messages.Children.Add(PendingCard(_pending));
        _messageScroll.UpdateLayout(); _messageScroll.ChangeView(null, _messageScroll.ScrollableHeight, null, true);
    }

    private UIElement PendingCard(PendingAction pending)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = "Vérification terminée · confirmation requise", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.Accent });
        stack.Children.Add(new TextBlock { Text = pending.Summary, FontSize = 13, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        if (pending.Changes.Count > 0)
            stack.Children.Add(new TextBlock { Text = string.Join("\n", pending.Changes.Select(kv => $"{kv.Key} : {kv.Value?.ToString() ?? "—"}")), FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var yes = new Button { Content = "Confirmer" }; yes.Click += async (_, _) => await ConfirmAsync(true);
        var no = new Button { Content = "Annuler" }; no.Click += async (_, _) => await ConfirmAsync(false);
        buttons.Children.Add(yes); buttons.Children.Add(no); stack.Children.Add(buttons);
        var card = UiKit.Card(13); UiKit.SetCardContent(card, stack); return card;
    }

    private void UpdateControls()
    {
        _lock.Content = _listenOnly ? "Écoute seule : oui" : "Écoute seule : non";
        _mute.Content = _muted ? "Voix : coupée" : "Voix : active";
        _send.IsEnabled = !_busy; _input.IsEnabled = !_busy; _listen.IsEnabled = !_busy;
        _busyRing.Visibility = _busy ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = _busy ? "Luma réfléchit…" : _status.Text;
    }

    private void StopSpeech()
    {
        try { _speechCancellation?.Cancel(); } catch { }
        _speechCancellation = null;
        _speechCompleted?.TrySetResult(false);
        _speechCompleted = null;
        try { _player?.Pause(); _player?.Dispose(); _player = null; } catch { }
        if (!_busy && _isActive) _status.Text = "Luma est prête";
    }

    private static string First(JsonNode? node, params string[] keys)
    {
        foreach (var key in keys) if (J.Str(node, key) is { Length: > 0 } value) return value;
        return "";
    }
}
