using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Lumaris.Services;

namespace Lumaris.Views;

/// Accueil — miroir de HomeView.swift : salutation + horloge + stats + liens.
public sealed class HomePage : LumarisPage
{
    private readonly TextBlock _clock;
    private readonly DispatcherTimer _timer;
    private readonly StackPanel _statsRow;
    private readonly TextBlock _hello;
    private readonly InfoBar _error;

    public HomePage()
    {
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var col = new StackPanel { Spacing = 16, Padding = new Thickness(24) };

        // Hero
        var hero = UiKit.Card(20);
        var heroPanel = new StackPanel { Spacing = 8 };
        var badge = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        badge.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = UiKit.Accent, VerticalAlignment = VerticalAlignment.Center });
        badge.Children.Add(new TextBlock { Text = "Espace personnel", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.SecondaryText });
        _hello = new TextBlock { FontSize = 32, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap };
        heroPanel.Children.Add(badge); heroPanel.Children.Add(_hello);
        heroPanel.Children.Add(new TextBlock
        {
            Text = "Tout ce dont vous avez besoin pour apprendre, organiser et progresser — réuni dans un seul espace.",
            FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap,
        });
        UiKit.SetCardContent(hero, heroPanel);
        col.Children.Add(hero);
        _error = UiKit.ErrorBar(null);
        col.Children.Add(_error);

        // Stats
        _statsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        col.Children.Add(_statsRow);

        // Liens rapides
        var links = new (string Title, string Route, string Glyph)[]
        {
            ("Tâches", "tasks", "\uE8D4"), ("Planning", "timetable", "\uE787"),
            ("Matières", "subjects", "\uEDA4"), ("ÉcoleDirecte", "school", "\uE8A5"),
            ("Intelligence IA", "ai", "\uE99A"), ("Luma", "luma", "\uE720"),
            ("Rejoindre un LumaQuiz", "lumaquiz", "\uE7FC"),
            ("Fichiers", "files", "\uE8B7"), ("Graphiques", "graph", "\uE9D2"), ("Websites", "websites", "\uE774"),
            ("Outils", "tools", "\uE8EF"), ("Compte", "account", "\uE77B"), ("Réglages", "settings", "\uE713"),
        };
        foreach (var (title, route, glyph) in links)
        {
            var r = route;
            var card = UiKit.Card(12);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 22, Foreground = UiKit.Accent });
            row.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText, VerticalAlignment = VerticalAlignment.Center, Width = 220 });
            row.Children.Add(new TextBlock { Text = "›", FontSize = 18, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
            card.Child = null;
            UiKit.SetCardContent(card, row);
            card.PointerPressed += (_, _) => ((MainWindow)App.MainWindowInstance!).NavigateTo(r);
            col.Children.Add(card);
        }

        scroll.Content = col;
        Content = scroll;

        _clock = new TextBlock { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Store.Changed += (_, _) => DispatcherQueue.TryEnqueue(Refresh);
        Refresh();
    }

    private void Refresh()
    {
        var user = Auth.Session?.Username ?? "vous";
        _hello.Text = $"Bonjour,\n{user}.";
        _error.IsOpen = !string.IsNullOrWhiteSpace(Store.LastError);
        if (_error.IsOpen) _error.Message = "Synchronisation Lumaris : " + Store.LastError;
        var now = DateTime.Now.ToString("HH:mm");
        var todayCount = Store.AllRows().Count(kv =>
        {
            var d = Services.J.Date(kv.Row, "remind_date") ?? Services.J.Date(kv.Row, "task_date");
            return d.HasValue && d.Value.Date == DateTime.Today;
        });
        _statsRow.Children.Clear();
        Stat("\uE8D4", todayCount.ToString(), "aujourd'hui");
        Stat("\uEDA4", Store.Subjects.Count.ToString(), "matières");
        Stat("\uE917", now, "heure");
    }

    private void Stat(string glyph, string value, string label)
    {
        var card = UiKit.Card(14);
        var sp = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new FontIcon { Glyph = glyph, FontSize = 20, Foreground = UiKit.Accent, HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = value, FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 18, Foreground = UiKit.PrimaryText, HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = UiKit.SecondaryText, HorizontalAlignment = HorizontalAlignment.Center });
        UiKit.SetCardContent(card, sp);
        _statsRow.Children.Add(card);
        ((FrameworkElement)card).Width = 140;
    }
}
