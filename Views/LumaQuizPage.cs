using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace Lumaris.Views;

/// Point d’entrée invité LumaQuiz : le site résout le code vers le worker qui
/// héberge la partie, y compris lorsque le créateur utilise une autre instance.
public sealed class LumaQuizPage : Page
{
    private readonly TextBox _code = new() { Header = "Code de la partie", PlaceholderText = "000000", MaxLength = 6, Width = 260, TextAlignment = TextAlignment.Center, FontSize = 24 };
    private readonly InfoBar _error = UiKit.ErrorBar(null);

    public LumaQuizPage()
    {
        var root = new StackPanel { Spacing = 16, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18) };
        var card = UiKit.Card(24, 22);
        var content = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(new FontIcon { Glyph = "\uE7FC", FontSize = 38, Foreground = UiKit.Accent, HorizontalAlignment = HorizontalAlignment.Center });
        content.Children.Add(new TextBlock { Text = "Rejoindre un LumaQuiz", FontSize = 26, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, HorizontalAlignment = HorizontalAlignment.Center });
        content.Children.Add(new TextBlock { Text = "Entre le code donné par le créateur. Tu rejoins la partie comme invité, sans compte Lumaris.", FontSize = 13, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 });
        content.Children.Add(_code);
        _error.MaxWidth = 420; content.Children.Add(_error);
        var join = new Button { Content = "Ouvrir la partie", MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Center };
        join.Click += async (_, _) => await JoinAsync();
        content.Children.Add(join);
        var site = new HyperlinkButton { Content = "Ouvrir la page LumaQuiz", NavigateUri = new Uri("https://lumaris.fr.eu.org/lumaquiz") };
        content.Children.Add(site);
        UiKit.SetCardContent(card, content); root.Children.Add(card); Content = root;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string query)
        {
            var value = query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith("code=", StringComparison.OrdinalIgnoreCase));
            if (value != null) _code.Text = Uri.UnescapeDataString(value[5..]);
        }
    }

    private async Task JoinAsync()
    {
        var code = new string(_code.Text.Where(char.IsDigit).ToArray());
        if (code.Length != 6)
        {
            _error.IsOpen = true; _error.Message = "Le code doit contenir six chiffres."; return;
        }
        _error.IsOpen = false;
        await Launcher.LaunchUriAsync(new Uri($"https://lumaris.fr.eu.org/lumaquiz?code={Uri.EscapeDataString(code)}"));
    }
}
