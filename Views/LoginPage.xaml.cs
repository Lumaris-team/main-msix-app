using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Login — miroir de LoginView.swift : le worker ne répond jamais en cas
/// d'échec → timeout/erreur HTTP = mauvais identifiants.
public sealed partial class LoginPage : Page
{
    private readonly TextBox _user = new() { PlaceholderText = "Identifiant", Width = 320 };
    private readonly PasswordBox _pass = new() { PlaceholderText = "Mot de passe", Width = 320 };
    private readonly TextBlock _error = new() { Foreground = new SolidColorBrush(Microsoft.UI.Color.FromArgb(255, 0xFF, 0x80, 0xAB)), TextWrapping = TextWrapping.Wrap, MaxWidth = 320, TextAlignment = TextAlignment.Center };
    private readonly Button _btn = new() { Content = "Se connecter", Width = 320, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ProgressRing _ring = new() { Width = 24, Height = 24, IsActive = false, Visibility = Visibility.Collapsed };

    public LoginPage()
    {
        InitializeComponent();
        var col = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Lumaris", FontSize = 40, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "Workspace, matières et révisions", FontSize = 14, Foreground = UiKit.SecondaryText, HorizontalAlignment = HorizontalAlignment.Center },
                new Border { Height = 20 },
                _user, _pass, _error, _btn, _ring,
            },
        };
        _btn.Click += OnLogin;
        _pass.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) OnLogin(null, null); };
        Content = new Viewbox { Child = col, Stretch = Stretch.Uniform };
    }

    private async void OnLogin(object? s, RoutedEventArgs? e)
    {
        if (_btn.IsEnabled == false) return;
        var username = _user.Text.Trim(); var password = _pass.Password;
        if (username.Length == 0 || password.Length == 0) return;
        _btn.IsEnabled = false; _ring.IsActive = true; _ring.Visibility = Visibility.Visible; _error.Text = "";
        try
        {
            await AuthOf().LoginAsync(username, password);
            ((MainWindow)App.MainWindowInstance!).OnLoginSuccess();
        }
        catch (AuthManager.AuthError)
        {
            _error.Text = "Identifiants incorrects";
        }
        catch (Exception ex)
        {
            _error.Text = ex.Message;
        }
        finally
        {
            _btn.IsEnabled = true; _ring.IsActive = false; _ring.Visibility = Visibility.Collapsed;
        }
    }

    private AuthManager AuthOf() => ((MainWindow)App.MainWindowInstance!).Auth;
}
