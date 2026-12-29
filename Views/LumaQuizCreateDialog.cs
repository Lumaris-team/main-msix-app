using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Lumaris.Services;

namespace Lumaris.Views;

/// Création de quiz depuis une matière ou un chapitre, avec les mêmes
/// réglages de génération et de commentaires que le site Lumaris.
public static class LumaQuizCreateDialog
{
    private static readonly (string Key, string Label)[] Formats =
    {
        ("choice", "Choix unique"), ("multi", "Choix multiples"),
        ("truefalse", "Vrai / faux"), ("written", "Réponse rédigée · correction IA"),
    };

    private static readonly (string Key, string Label)[] Providers =
    {
        ("gemini", "Gemini"), ("groq", "Groq"), ("workers", "Workers AI"),
        ("openai", "OpenAI"), ("anthropic", "Anthropic"), ("openrouter", "OpenRouter"),
    };

    public static async Task ShowAsync(XamlRoot xamlRoot, ApiClient api, int subjectId, string subjectName,
        List<JsonObject> chapters, JsonObject? fixedChapter = null)
    {
        var usableChapters = chapters.Where(chapter =>
            !string.IsNullOrWhiteSpace(J.Str(chapter, "body")) ||
            !string.IsNullOrWhiteSpace(J.Str(chapter, "raw_lessons")) ||
            !string.IsNullOrWhiteSpace(J.Str(chapter, "raw_recorded_lessons"))).ToList();
        var scope = new ComboBox { Header = "Contenu", HorizontalAlignment = HorizontalAlignment.Stretch };
        scope.Items.Add(new ComboBoxItem { Content = "Toute la matière", Tag = "subject" });
        foreach (var chapter in usableChapters)
            scope.Items.Add(new ComboBoxItem { Content = J.Str(chapter, "lesson_name"), Tag = J.Int(chapter, "lesson_id") });
        scope.SelectedIndex = 0;
        scope.Visibility = fixedChapter == null ? Visibility.Visible : Visibility.Collapsed;

        var count = new NumberBox { Header = "Nombre de questions", Value = 10, Minimum = 3, Maximum = 30, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        var difficulty = new ComboBox { Header = "Difficulté", HorizontalAlignment = HorizontalAlignment.Stretch };
        for (var level = 1; level <= 5; level++) difficulty.Items.Add(new ComboBoxItem { Content = $"{level} / 5", Tag = level });
        difficulty.SelectedIndex = 2;
        var time = new NumberBox { Header = "Temps par question · secondes", Value = 20, Minimum = 5, Maximum = 120, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };

        var formatChoices = new Dictionary<string, CheckBox>();
        var formatStack = new StackPanel { Spacing = 5 };
        foreach (var (key, label) in Formats)
        {
            var choice = new CheckBox { Content = label, IsChecked = true };
            formatChoices[key] = choice; formatStack.Children.Add(choice);
        }
        var knowledgeReport = new CheckBox { Content = "Préparer un bilan individuel à la fin", IsChecked = false };
        var reportHint = new TextBlock
        {
            Text = "L’IA repère les notions à revoir pour chaque joueur. Dans l’écran de contrôle, tu pourras choisir qui reçoit son bilan.",
            FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        };

        var commentaryEnabled = new CheckBox { Content = "Activer les commentaires de Luma", IsChecked = true };
        var commentaryStyle = new ComboBox { Header = "Ton", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (key, label) in new[] { ("normal", "Normal et encourageant"), ("funny", "Drôle"), ("teasing", "Taquin, sans méchanceté") })
            commentaryStyle.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        commentaryStyle.SelectedIndex = 1;
        var commentsPlayers = new CheckBox { Content = "Écran des joueurs", IsChecked = true };
        var commentsHost = new CheckBox { Content = "Écran de contrôle", IsChecked = false };
        var commentsAfter = new CheckBox { Content = "Après chaque question", IsChecked = false };
        var commentsFinal = new CheckBox { Content = "Au classement final", IsChecked = true };
        var commentaryOptions = new StackPanel { Spacing = 7, Children = { commentaryStyle, commentsPlayers, commentsHost, commentsAfter, commentsFinal } };
        commentaryEnabled.Toggled += (_, _) => commentaryOptions.IsEnabled = commentaryEnabled.IsChecked == true;

        var graderProvider = new ComboBox { Header = "Fournisseur du correcteur", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (key, label) in Providers) graderProvider.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        graderProvider.SelectedIndex = 0;
        var graderModel = new ComboBox { Header = "Modèle de correction", HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = false };
        var graderStatus = new TextBlock { FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap };
        var graderPanel = new StackPanel { Spacing = 7, Children = { graderProvider, graderModel, graderStatus } };
        var writtenEnabled = formatChoices["written"];

        var error = UiKit.ErrorBar(null);
        var progress = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Visibility = Visibility.Collapsed };
        progress.Children.Add(new ProgressRing { Width = 19, Height = 19, IsActive = true });
        progress.Children.Add(new TextBlock { Text = "L’IA prépare les questions…", FontSize = 12, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });

        var form = new StackPanel { Spacing = 12, MinWidth = 460 };
        form.Children.Add(new TextBlock { Text = fixedChapter == null ? $"Créer un LumaQuiz · {subjectName}" : $"Créer un LumaQuiz · {J.Str(fixedChapter, "lesson_name")}", FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
        form.Children.Add(new TextBlock { Text = "L’IA construit les questions à partir du contenu déjà enregistré dans cette matière. Le code expire après six heures.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        if (fixedChapter == null) form.Children.Add(scope);
        var settings = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        settings.Children.Add(count); settings.Children.Add(difficulty); settings.Children.Add(time); form.Children.Add(settings);
        form.Children.Add(Section("Types de questions", formatStack));
        form.Children.Add(Section("Commentaires de Luma", new StackPanel { Spacing = 7, Children = { commentaryEnabled, commentaryOptions } }));
        form.Children.Add(Section("Bilan individuel", new StackPanel { Spacing = 5, Children = { knowledgeReport, reportHint } }));
        form.Children.Add(Section("IA de correction et de bilan", graderPanel));
        form.Children.Add(progress); form.Children.Add(error);

        var dialog = new ContentDialog
        {
            Title = "LumaQuiz", Content = new ScrollViewer { Content = form, MaxHeight = 600 },
            PrimaryButtonText = "Générer le quiz", CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = xamlRoot,
        };
        var modelRequest = 0;
        var loadedProvider = "";
        var generated = false;

        async Task LoadModelsAsync()
        {
            var provider = (graderProvider.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "gemini";
            var request = ++modelRequest;
            loadedProvider = ""; graderModel.IsEnabled = false;
            graderModel.Items.Clear(); graderModel.Items.Add(new ComboBoxItem { Content = "Chargement du catalogue…", Tag = "" }); graderModel.SelectedIndex = 0;
            graderStatus.Text = "Lecture du catalogue de modèles disponible pour ce compte.";
            try
            {
                var models = await api.AiModelsAsync(provider);
                if (request != modelRequest) return;
                graderModel.Items.Clear();
                foreach (var item in models)
                {
                    var id = J.Str(item, "id");
                    if (id.Length == 0) continue;
                    var label = J.Str(item, "label") is { Length: > 0 } name ? name : id;
                    graderModel.Items.Add(new ComboBoxItem { Content = label, Tag = id });
                }
                loadedProvider = provider;
                graderModel.IsEnabled = graderModel.Items.Count > 0;
                graderModel.SelectedIndex = graderModel.Items.Count > 0 ? 0 : -1;
                graderStatus.Text = graderModel.Items.Count > 0
                    ? $"{graderModel.Items.Count} modèle{(graderModel.Items.Count == 1 ? "" : "s")} disponible{(graderModel.Items.Count == 1 ? "" : "s")}."
                    : "Aucun modèle disponible pour ce fournisseur. Vérifie sa configuration dans Réglages → IA.";
            }
            catch (Exception ex)
            {
                if (request != modelRequest) return;
                graderModel.Items.Clear(); graderModel.IsEnabled = false; loadedProvider = "";
                graderStatus.Text = "Catalogue indisponible : " + ex.Message;
            }
        }

        graderProvider.SelectionChanged += async (_, _) => await LoadModelsAsync();
        void SyncGraderPanel()
        {
            var needsModel = writtenEnabled.IsChecked == true || knowledgeReport.IsChecked == true;
            graderPanel.Visibility = needsModel ? Visibility.Visible : Visibility.Collapsed;
            var hasWritten = writtenEnabled.IsChecked == true;
            graderProvider.Header = hasWritten ? "IA de correction et de bilan" : "IA du bilan individuel";
        }
        writtenEnabled.Toggled += (_, _) => SyncGraderPanel();
        knowledgeReport.Toggled += (_, _) => SyncGraderPanel();
        SyncGraderPanel();
        await LoadModelsAsync();
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (generated) return;
            args.Cancel = true;
            error.IsOpen = false;
            var selectedFormats = formatChoices.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray();
            if (selectedFormats.Length == 0)
            { error.Message = "Choisis au moins un type de question."; error.IsOpen = true; return; }
            var provider = (graderProvider.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "gemini";
            var model = (graderModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            var reportEnabled = knowledgeReport.IsChecked == true;
            if ((selectedFormats.Contains("written") || reportEnabled) && (loadedProvider != provider || model.Length == 0))
            { error.Message = "Choisis un modèle IA disponible pour la correction ou le bilan."; error.IsOpen = true; return; }

            var selectedScope = (scope.SelectedItem as ComboBoxItem)?.Tag;
            var payload = new JsonObject
            {
                ["count"] = (int)Math.Clamp(Math.Round(count.Value), 3, 30),
                ["difficulty"] = (difficulty.SelectedItem as ComboBoxItem)?.Tag is int level ? level : 3,
                ["time_per_question"] = (int)Math.Clamp(Math.Round(time.Value), 5, 120),
                ["formats"] = new JsonArray(selectedFormats.Select(format => (JsonNode?)JsonValue.Create(format)).ToArray()),
                ["knowledge_report"] = new JsonObject { ["enabled"] = reportEnabled },
                ["commentary"] = new JsonObject
                {
                    ["enabled"] = commentaryEnabled.IsChecked == true,
                    ["style"] = (commentaryStyle.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "normal",
                    ["screens"] = new JsonObject { ["players"] = commentsPlayers.IsChecked == true, ["host"] = commentsHost.IsChecked == true },
                    ["moments"] = new JsonObject { ["after_question"] = commentsAfter.IsChecked == true, ["final_ranking"] = commentsFinal.IsChecked == true },
                },
            };
            if (fixedChapter != null)
            {
                payload["scope"] = "chapter"; payload["chapter_id"] = J.Int(fixedChapter, "lesson_id");
                payload["subject_id"] = subjectId;
            }
            else if (selectedScope is int chapterId && chapterId > 0)
            {
                payload["scope"] = "chapter"; payload["chapter_id"] = chapterId; payload["subject_id"] = subjectId;
            }
            else { payload["scope"] = "subject"; payload["subject_id"] = subjectId; }
            if (selectedFormats.Contains("written") || reportEnabled) { payload["grader_provider"] = provider; payload["grader_model"] = model; }

            progress.Visibility = Visibility.Visible; dialog.IsPrimaryButtonEnabled = false;
            try
            {
                var quiz = await api.CreateQuizAsync(payload);
                generated = true;
                dialog.Title = "LumaQuiz prêt";
                dialog.PrimaryButtonText = "Fermer"; dialog.CloseButtonText = "";
                dialog.IsPrimaryButtonEnabled = true;
                dialog.Content = BuildResult(quiz);
            }
            catch (Exception ex)
            {
                error.Message = ex.Message; error.IsOpen = true;
                dialog.IsPrimaryButtonEnabled = true;
            }
            finally { progress.Visibility = Visibility.Collapsed; }
        };
        await dialog.ShowAsync();
    }

    private static UIElement Section(string title, UIElement content)
    {
        var stack = new StackPanel { Spacing = 7 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText });
        stack.Children.Add(content);
        var card = UiKit.Card(11); UiKit.SetCardContent(card, stack); return card;
    }

    private static UIElement BuildResult(JsonObject quiz)
    {
        var code = J.Str(quiz, "code");
        var fetchKey = J.Str(quiz, "fetch_key");
        var username = App.MainWindowInstance?.Auth.Session?.Username ?? "";
        var hostUrl = Config.LumaQuizWorkerBase(username) + $"/host?code={Uri.EscapeDataString(code)}#key={Uri.EscapeDataString(fetchKey)}";
        var inviteUrl = Config.SiteBase + "/lumaquiz?code=" + Uri.EscapeDataString(code);
        var root = new StackPanel { Spacing = 12, MinWidth = 460 };
        var card = UiKit.Card(15);
        var summary = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        summary.Children.Add(new TextBlock { Text = J.Str(quiz, "title"), FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        summary.Children.Add(new TextBlock { Text = $"{J.Int(quiz, "questions_count")} questions · expire après six heures", FontSize = 12, Foreground = UiKit.SecondaryText, TextAlignment = TextAlignment.Center });
        summary.Children.Add(new TextBlock { Text = code, FontSize = 42, FontWeight = Microsoft.UI.Text.FontWeights.Bold, CharacterSpacing = 180, Foreground = UiKit.Accent, HorizontalAlignment = HorizontalAlignment.Center });
        summary.Children.Add(new TextBlock { Text = "Partage ce code avec les joueurs. Le lien hôte reste privé.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        UiKit.SetCardContent(card, summary); root.Children.Add(card);

        var actions = new StackPanel { Spacing = 8 };
        var host = new Button { Content = "Ouvrir l’écran de contrôle", HorizontalAlignment = HorizontalAlignment.Stretch };
        host.Click += async (_, _) =>
        {
            if (!Uri.TryCreate(hostUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                return;
            await Launcher.LaunchUriAsync(uri);
        };
        actions.Children.Add(host);
        var join = new Button { Content = "Participer à ce quiz", HorizontalAlignment = HorizontalAlignment.Stretch };
        join.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(inviteUrl));
        actions.Children.Add(join);
        var copy = new Button { Content = "Copier le lien d’invitation", HorizontalAlignment = HorizontalAlignment.Stretch };
        copy.Click += (_, _) =>
        {
            var package = new DataPackage(); package.SetText(inviteUrl); Clipboard.SetContent(package); Clipboard.Flush();
        };
        actions.Children.Add(copy);
        root.Children.Add(actions);
        root.Children.Add(new TextBlock { Text = "Le créateur peut garder l’écran de contrôle ouvert et rejoindre la partie avec le lien de participation.", FontSize = 11, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        return new ScrollViewer { Content = root, MaxHeight = 560 };
    }
}
