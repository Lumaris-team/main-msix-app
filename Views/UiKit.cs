using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Lumaris.Views;

/// Helpers UI partagés — équivalent des composants Swift (GlassCard,
/// PillPicker, EmptyState) en style Fluent/WinUI.
public static class UiKit
{
    public static bool CompactDensity { get; set; }
    public static bool ReduceMotion { get; set; }
    public static Brush Accent => Res<SolidColorBrush>("AccentBrush");
    public static Brush AccentStrong => Res<SolidColorBrush>("AccentStrongBrush");
    public static Brush CardFill => new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    public static Brush CardBorder => new SolidColorBrush(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF));
    public static Brush PrimaryText => Res<Brush>("PrimaryTextBrush");
    public static Brush SecondaryText => Res<Brush>("SecondaryTextBrush");

    private static T Res<T>(string key) where T : class =>
        Application.Current.Resources.TryGetValue(key, out var v) && v is T t ? t :
        key == "AccentBrush" ? new SolidColorBrush(Color.FromArgb(255, 0, 0xD4, 0xFF)) as T :
        new SolidColorBrush(Colors.White) as T;

    /// Carte translucide arrondie — miroir de .themeCard().
    public static Border Card(double padding = 14, double radius = 12)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(radius),
            Background = CardFill,
            BorderBrush = CardBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(CompactDensity ? Math.Min(padding, 10) : padding),
            Child = new Grid(),
        };
    }

    /// Remplit le contenu d'une Card.
    public static void SetCardContent(Border card, UIElement content)
    {
        if (card.Child is Grid g) { g.Children.Clear(); g.Children.Add(content); }
        else card.Child = content;
    }

    /// Sélecteur en capsules — miroir de PillPicker.
    public static StackPanel PillPicker(IReadOnlyList<string> options, int selected, Action<int> onSelect)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        for (var i = 0; i < options.Count; i++)
        {
            var idx = i;
            var btn = new Button
            {
                Content = options[i],
                Padding = new Thickness(14, 7, 14, 7),
                CornerRadius = new CornerRadius(16),
            };
            UpdatePill(btn, i == selected);
            btn.Click += (_, _) => onSelect(idx);
            panel.Children.Add(btn);
        }
        return panel;

        static void UpdatePill(Button b, bool sel)
        {
            b.Background = sel ? Accent : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            b.Foreground = sel ? new SolidColorBrush(Colors.White) : SecondaryText;
        }
    }

    /// En-tête de section de liste groupée (pastille couleur optionnelle).
    public static StackPanel GroupHeader(string title, int count, string? color = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 4) };
        if (!string.IsNullOrEmpty(color) && Services.J.Hex(color) is { } c)
            sp.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock
        {
            Text = $"{title}  ·  {count}", FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 15, Foreground = PrimaryText,
        });
        return sp;
    }

    /// État vide.
    public static StackPanel EmptyState(string title, string subtitle)
    {
        return new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 8,
            Margin = new Thickness(0, 60, 0, 0),
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = PrimaryText },
                new TextBlock { Text = subtitle, FontSize = 13, Foreground = SecondaryText, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, TextAlignment = TextAlignment.Center },
            },
        };
    }

    /// InfoBar d'erreur standard.
    public static InfoBar ErrorBar(string? message)
    {
        return new InfoBar
        {
            Message = message ?? "", Severity = InfoBarSeverity.Error,
            IsOpen = !string.IsNullOrEmpty(message), IsClosable = true,
        };
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} o";
        var kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:F0} Ko";
        var mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:F1} Mo";
        return $"{mb / 1024.0:F2} Go";
    }
}
