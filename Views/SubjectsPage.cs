using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Matières — miroir de SubjectsView.swift : cartes matières → détail
/// (chapitres, ajout/suppression) → détail chapitre (flashcards retournables).
public sealed class SubjectsPage : LumarisPage
{
    private readonly StackPanel _list;
    private readonly InfoBar _error;

    public SubjectsPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Matières", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        var addBtn = new Button { Content = "+", FontSize = 20, Width = 44, Height = 44, CornerRadius = new CornerRadius(22), VerticalAlignment = VerticalAlignment.Top };
        addBtn.Click += async (_, _) => await ShowEditorAsync(null);
        Grid.SetColumn(addBtn, 1); header.Children.Add(addBtn);
        root.Children.Add(header);

        _error = UiKit.ErrorBar(null); root.Children.Add(_error);

        _list = new StackPanel { Spacing = 8 };
        root.Children.Add(_list);

        Store.Changed += (_, _) => DispatcherQueue.TryEnqueue(Rebuild);
        Rebuild();
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        if (Store.Subjects.Count == 0 && !Store.IsLoading)
        {
            _list.Children.Add(UiKit.EmptyState("Aucune matière", "Créez votre première matière avec +."));
            return;
        }
        foreach (var s in Store.Subjects)
        {
            var row = s;
            var sid = J.Int(row, "subject_id");
            var chs = Store.ChaptersOf(sid);
            var card = UiKit.Card(14);
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var letter = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0x00, 0xD4, 0xFF)),
                Child = new TextBlock
                {
                    Text = (J.Str(row, "subject_name") is { Length: > 0 } n ? n[..1] : "?").ToUpperInvariant(),
                    FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = UiKit.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            grid.Children.Add(letter);
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
            body.Children.Add(new TextBlock { Text = J.Str(row, "subject_name"), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText });
            body.Children.Add(new TextBlock { Text = $"{chs.Count} chapitre{(chs.Count > 1 ? "s" : "")}", FontSize = 12, Foreground = UiKit.SecondaryText });
            Grid.SetColumn(body, 1); grid.Children.Add(body);
            UiKit.SetCardContent(card, grid);
            card.PointerPressed += (_, _) => _ = ShowSubjectDetailAsync(row);
            _list.Children.Add(card);
        }
    }

    // MARK: - Détail matière

    private async Task ShowSubjectDetailAsync(JsonObject subject)
    {
        var sid = J.Int(subject, "subject_id");
        var dlg = new ContentDialog
        {
            Title = J.Str(subject, "subject_name"),
            PrimaryButtonText = "Fermer",
            SecondaryButtonText = "Modifier",
            CloseButtonText = "Supprimer",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        var root = new StackPanel { Spacing = 12, MinWidth = 460 };

        var info = UiKit.Card(12);
        var ip = new StackPanel { Spacing = 6 };
        if (J.Str(subject, "ed_subject_code").Length > 0)
            ip.Children.Add(Row("Code ED", J.Str(subject, "ed_subject_code")));
        UiKit.SetCardContent(info, ip);
        root.Children.Add(info);

        var createQuiz = new Button { Content = "Créer un LumaQuiz sur toute la matière", HorizontalAlignment = HorizontalAlignment.Left };
        createQuiz.Click += async (_, _) =>
        {
            dlg.Hide();
            await LumaQuizCreateDialog.ShowAsync(XamlRoot, Api, sid, J.Str(subject, "subject_name"), Store.ChaptersOf(sid));
        };
        root.Children.Add(createQuiz);

        var chHeader = new TextBlock { Text = $"Chapitres ({Store.ChaptersOf(sid).Count})", FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 14, Foreground = UiKit.PrimaryText };
        root.Children.Add(chHeader);

        var chList = new StackPanel { Spacing = 8 };
        foreach (var c in Store.ChaptersOf(sid))
        {
            var row = c;
            var card = UiKit.Card(10);
            var sp = new StackPanel { Spacing = 4 };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock { Text = J.Str(row, "lesson_name"), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center });
            if (J.Bool(row, "awaiting_evaluation"))
                titleRow.Children.Add(new TextBlock { Text = "Évaluation attendue", FontSize = 10, Foreground = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xFF, 0x9F, 0x43)), VerticalAlignment = VerticalAlignment.Center });
            var fcCount = FlashcardsOf(row).Count;
            if (fcCount > 0)
                titleRow.Children.Add(new TextBlock { Text = $"{fcCount} cartes", FontSize = 10, Foreground = UiKit.Accent, VerticalAlignment = VerticalAlignment.Center });
            if (J.Date(row, "tests_date") is { } td)
                titleRow.Children.Add(new TextBlock { Text = $"Test : {J.FmtDate(td)}", FontSize = 11, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(titleRow);
            UiKit.SetCardContent(card, sp);
            card.PointerPressed += async (_, _) => { dlg.Hide(); await ShowChapterDetailAsync(row); };
            chList.Children.Add(card);
        }
        var addCh = new Button { Content = "+ Ajouter un chapitre", HorizontalAlignment = HorizontalAlignment.Left };
        addCh.Click += async (_, _) => { dlg.Hide(); await ShowChapterEditorAsync(null, sid); };
        chList.Children.Add(addCh);
        root.Children.Add(chList);

        dlg.Content = new ScrollViewer { Content = root, MaxHeight = 520 };
        dlg.SecondaryButtonClick += async (_, _) => { dlg.Hide(); await ShowEditorAsync(subject); };
        dlg.CloseButtonClick += async (_, _) =>
        {
            await RunAsync(() => Store.DeleteSubjectAsync(sid), m => _error.Message = m);
        };
        await dlg.ShowAsync();
    }

    private static StackPanel Row(string label, string value) => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 10,
        Children =
        {
            new TextBlock { Text = label, Width = 90, Foreground = UiKit.SecondaryText, FontSize = 12 },
            new TextBlock { Text = value, Foreground = UiKit.PrimaryText, FontSize = 12 },
        },
    };

    // MARK: - Détail chapitre

    internal static List<JsonObject> FlashcardsOf(JsonObject chapter)
    {
        var raw = J.Str(chapter, "flashcards");
        if (raw.Length == 0 || raw == "[]") return new List<JsonObject>();
        try
        {
            var node = JsonNode.Parse(raw);
            if (node is JsonObject o && o["cards"] is JsonArray cards) return cards.OfType<JsonObject>().ToList();
            if (node is JsonArray arr) return arr.OfType<JsonObject>().ToList();
        }
        catch { }
        return new List<JsonObject>();
    }

    private async Task ShowChapterDetailAsync(JsonObject chapter, HashSet<int>? revealed = null)
    {
        revealed ??= new HashSet<int>();
        var lid = J.Int(chapter, "lesson_id");
        var cards = FlashcardsOf(chapter);

        var dlg = new ContentDialog
        {
            Title = J.Str(chapter, "lesson_name"),
            PrimaryButtonText = "Fermer",
            SecondaryButtonText = "Modifier",
            CloseButtonText = "Supprimer",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        var root = new StackPanel { Spacing = 10, MinWidth = 460 };

        void Field(string label, string value)
        {
            if (value.Length == 0) return;
            var rp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            rp.Children.Add(new TextBlock { Text = label, Width = 110, Foreground = UiKit.SecondaryText, FontSize = 12 });
            rp.Children.Add(new TextBlock { Text = value, Foreground = UiKit.PrimaryText, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            root.Children.Add(rp);
        }

        Field("Matière", Store.SubjectName(J.Int(chapter, "subject_id")));
        if (J.Date(chapter, "session_date") is { } sd) Field("Séance", J.FmtDate(sd));
        if (J.Date(chapter, "tests_date") is { } td) Field("Prochain test", J.FmtDate(td));
        if (J.Str(chapter, "lesson_description").Length > 0) Field("Description", J.Str(chapter, "lesson_description"));
        if (J.Str(chapter, "teacher_notes").Length > 0) Field("Notes de la prof", J.Str(chapter, "teacher_notes"));
        if (J.Str(chapter, "body").Length > 0) Field("Cours", J.Str(chapter, "body"));
        if (J.Str(chapter, "raw_lessons").Length > 0) Field("Support de cours", J.Str(chapter, "raw_lessons"));

        var graphButton = new Button { Content = "Ouvrir le laboratoire de graphiques", HorizontalAlignment = HorizontalAlignment.Left };
        graphButton.Click += (_, _) =>
        {
            dlg.Hide();
            GraphPage.PendingSubjectId = J.Int(chapter, "subject_id");
            ((MainWindow)App.MainWindowInstance!).NavigateTo("graph");
        };
        root.Children.Add(graphButton);

        var quizButton = new Button { Content = "Créer un LumaQuiz sur ce chapitre", HorizontalAlignment = HorizontalAlignment.Left };
        quizButton.Click += async (_, _) =>
        {
            dlg.Hide();
            var subjectId = J.Int(chapter, "subject_id");
            await LumaQuizCreateDialog.ShowAsync(XamlRoot, Api, subjectId, Store.SubjectName(subjectId), Store.ChaptersOf(subjectId), chapter);
        };
        root.Children.Add(quizButton);

        if (cards.Count > 0)
        {
            root.Children.Add(new TextBlock { Text = $"Flashcards ({cards.Count}) — cliquez pour retourner", FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 13, Foreground = UiKit.PrimaryText });
            for (var i = 0; i < cards.Count; i++)
            {
                var idx = i;
                var card = cards[i];
                var fc = UiKit.Card(10);
                var sp = new StackPanel { Spacing = 6 };
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                head.Children.Add(new TextBlock { Text = $"Carte {i + 1}", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.Accent });
                if (J.Str(card, "kind") is { Length: > 0 } kind)
                    head.Children.Add(new TextBlock { Text = kind, FontSize = 10, Foreground = UiKit.SecondaryText });
                head.Children.Add(new TextBlock { Text = revealed.Contains(idx) ? "👁" : "👁‍🗨", FontSize = 11, Foreground = UiKit.SecondaryText, HorizontalAlignment = HorizontalAlignment.Right });
                sp.Children.Add(head);
                sp.Children.Add(new TextBlock { Text = J.Str(card, "front"), FontSize = 13, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
                if (revealed.Contains(idx))
                    sp.Children.Add(new TextBlock { Text = J.Str(card, "back"), FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
                UiKit.SetCardContent(fc, sp);
                fc.PointerPressed += (_, _) =>
                {
                    if (revealed.Contains(idx)) revealed.Remove(idx); else revealed.Add(idx);
                    dlg.Hide();
                    _ = ShowChapterDetailAsync(chapter, revealed);
                };
                root.Children.Add(fc);
            }
        }

        dlg.Content = new ScrollViewer { Content = root, MaxHeight = 560 };
        dlg.SecondaryButtonClick += async (_, _) => { dlg.Hide(); await ShowChapterEditorAsync(chapter); };
        dlg.CloseButtonClick += async (_, _) =>
        {
            await RunAsync(() => Store.DeleteChapterAsync(lid), m => _error.Message = m);
        };
        await dlg.ShowAsync();
    }

    // MARK: - Éditeurs

    private async Task ShowEditorAsync(JsonObject? subject)
    {
        var isNew = subject == null;
        var name = new TextBox { Header = "Nom", Text = isNew ? "" : J.Str(subject, "subject_name") };
        var edCode = new TextBox { Header = "Code ED", Text = isNew ? "" : J.Str(subject, "ed_subject_code") };
        var edName = new TextBox { Header = "Nom ED", Text = isNew ? "" : J.Str(subject, "ed_subject_name") };
        var comments = new TextBox { Header = "Commentaires", AcceptsReturn = true, Height = 60, TextWrapping = TextWrapping.Wrap, Text = isNew ? "" : J.Str(subject, "comments") };
        var teacherNotes = new TextBox { Header = "Notes de la prof — attentes & style de test", AcceptsReturn = true, Height = 80, TextWrapping = TextWrapping.Wrap, Text = isNew ? "" : J.Str(subject, "teacher_notes") };
        var error = UiKit.ErrorBar(null);
        var dlg = new ContentDialog
        {
            Title = isNew ? "Nouvelle matière" : "Modifier la matière",
            PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
            Content = new StackPanel { Spacing = 10, MinWidth = 420, Children = { name, edCode, edName, comments, teacherNotes, error } },
        };
        dlg.PrimaryButtonClick += async (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { args.Cancel = true; error.IsOpen = true; error.Message = "Le nom est requis."; return; }
            args.Cancel = true;
            var fields = new JsonObject
            {
                ["subject_name"] = name.Text.Trim(), ["ed_subject_code"] = edCode.Text,
                ["ed_subject_name"] = edName.Text, ["comments"] = comments.Text,
                ["teacher_notes"] = teacherNotes.Text,
            };
            try
            {
                if (isNew) await Store.CreateSubjectAsync(fields);
                else await Store.UpdateSubjectAsync(J.Int(subject, "subject_id"), fields);
                dlg.Hide();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dlg.ShowAsync();
    }

    private async Task ShowChapterEditorAsync(JsonObject? chapter, int presetSubjectId = 0)
    {
        var isNew = chapter == null;
        var name = new TextBox { Header = "Nom", Text = isNew ? "" : J.Str(chapter, "lesson_name") };

        var subjectCombo = new ComboBox { Header = "Matière", Width = 300 };
        subjectCombo.Items.Add(new ComboBoxItem { Content = "—", Tag = 0 });
        foreach (var s in Store.Subjects)
            subjectCombo.Items.Add(new ComboBoxItem { Content = J.Str(s, "subject_name"), Tag = J.Int(s, "subject_id") });
        var preset = isNew ? presetSubjectId : J.Int(chapter, "subject_id");
        for (var i = 0; i < subjectCombo.Items.Count; i++)
            if (subjectCombo.Items[i] is ComboBoxItem { Tag: int id } && id == preset) { subjectCombo.SelectedIndex = i; break; }

        var desc = new TextBox { Header = "Description", AcceptsReturn = true, Height = 60, TextWrapping = TextWrapping.Wrap, Text = isNew ? "" : J.Str(chapter, "lesson_description") };
        var hasSession = new CheckBox { Content = "Date de séance", IsChecked = !isNew && J.Date(chapter, "session_date") != null };
        var sessionDate = new DatePicker { Date = (!isNew && J.Date(chapter, "session_date") is { } sd) ? new DateTimeOffset(sd) : DateTimeOffset.Now };
        var hasTest = new CheckBox { Content = "Prochain test", IsChecked = !isNew && J.Date(chapter, "tests_date") != null };
        var testDate = new DatePicker { Date = (!isNew && J.Date(chapter, "tests_date") is { } td) ? new DateTimeOffset(td) : DateTimeOffset.Now };
        var awaitingEval = new CheckBox { Content = "En attente d'évaluation", IsChecked = !isNew && J.Bool(chapter, "awaiting_evaluation") };
        var isYearly = new CheckBox { Content = "Annuel", IsChecked = !isNew && J.Bool(chapter, "is_yearly") };
        var teacherNotes = new TextBox { Header = "Notes de la prof", AcceptsReturn = true, Height = 70, TextWrapping = TextWrapping.Wrap, Text = isNew ? "" : J.Str(chapter, "teacher_notes") };
        var body = new TextBox { Header = "Corps du cours", AcceptsReturn = true, Height = 100, TextWrapping = TextWrapping.Wrap, Text = isNew ? "" : J.Str(chapter, "body") };
        var error = UiKit.ErrorBar(null);

        var dlg = new ContentDialog
        {
            Title = isNew ? "Nouveau chapitre" : "Modifier le chapitre",
            PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
            Content = new ScrollViewer
            {
                MaxHeight = 560,
                Content = new StackPanel
                {
                    Spacing = 10, MinWidth = 460,
                    Children = { name, subjectCombo, desc, hasSession, sessionDate, hasTest, testDate, awaitingEval, isYearly, teacherNotes, body, error },
                },
            },
        };
        dlg.PrimaryButtonClick += async (_, args) =>
        {
            var subjectId = subjectCombo.SelectedItem is ComboBoxItem { Tag: int id } ? id : 0;
            if (string.IsNullOrWhiteSpace(name.Text) || subjectId == 0)
            {
                args.Cancel = true; error.IsOpen = true;
                error.Message = subjectId == 0 ? "Choisissez une matière." : "Le nom est requis.";
                return;
            }
            args.Cancel = true;
            var fields = new JsonObject
            {
                ["lesson_name"] = name.Text.Trim(), ["subject_id"] = subjectId,
                ["lesson_description"] = desc.Text, ["teacher_notes"] = teacherNotes.Text,
                ["body"] = body.Text,
                ["awaiting_evaluation"] = awaitingEval.IsChecked == true ? 1 : 0,
                ["is_yearly"] = isYearly.IsChecked == true ? 1 : 0,
                ["tests_date"] = hasTest.IsChecked == true ? testDate.Date?.DateTime.ToString("yyyy-MM-dd") ?? "" : "",
                ["session_date"] = hasSession.IsChecked == true ? sessionDate.Date?.DateTime.ToString("yyyy-MM-dd") ?? "" : "",
            };
            try
            {
                if (isNew) await Store.CreateChapterAsync(fields);
                else await Store.UpdateChapterAsync(J.Int(chapter, "lesson_id"), fields);
                dlg.Hide();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dlg.ShowAsync();
    }
}
