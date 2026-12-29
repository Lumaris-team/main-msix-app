using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Lumaris.Services;

namespace Lumaris.Views;

/// Profil, notifications du compte et historique de connexions, par les
/// routes authentifiées déjà partagées avec le site Lumaris.
public sealed class AccountPage : LumarisPage
{
    private readonly TextBox _firstName = new() { Header = "Prénom", MaxLength = 60, Width = 260 };
    private readonly TextBox _lastName = new() { Header = "Nom", MaxLength = 60, Width = 260 };
    private readonly PasswordBox _currentPassword = new() { Header = "Mot de passe actuel", MaxLength = 200 };
    private readonly PasswordBox _newPassword = new() { Header = "Nouveau mot de passe", MaxLength = 200 };
    private readonly PasswordBox _confirmPassword = new() { Header = "Confirmer le nouveau mot de passe", MaxLength = 200 };
    private readonly TextBlock _identity = new() { FontSize = 13, Foreground = UiKit.SecondaryText };
    private readonly TextBlock _profileStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText };
    private readonly TextBlock _passwordStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText };
    private readonly TextBlock _notificationStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText };
    private readonly TextBlock _loginStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.SecondaryText };
    private readonly StackPanel _notifications = new() { Spacing = 7 };
    private readonly StackPanel _logins = new() { Spacing = 7 };
    private readonly Button _readAll = new() { Content = "Tout marquer comme lu" };
    private readonly Button _moreLogins = new() { Content = "Charger plus de connexions", Visibility = Visibility.Collapsed };
    private readonly InfoBar _error = UiKit.ErrorBar(null);
    private string? _loginCursor;
    private bool _hasMoreLogins;
    private bool _loginLoading;

    public AccountPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 22), Spacing = 14, MaxWidth = 900 };
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        root.Children.Add(new TextBlock { Text = "Compte", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        _identity.Text = Auth.Session?.Username ?? "Compte Lumaris";
        root.Children.Add(_identity);
        root.Children.Add(_error);

        var profileCard = UiKit.Card(15);
        var profile = new StackPanel { Spacing = 10 };
        profile.Children.Add(Title("Profil"));
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        nameRow.Children.Add(_firstName); nameRow.Children.Add(_lastName); profile.Children.Add(nameRow);
        var saveProfile = new Button { Content = "Enregistrer le profil" };
        saveProfile.Click += async (_, _) =>
        {
            saveProfile.IsEnabled = false; _error.IsOpen = false;
            try
            {
                var result = await Api.SaveAccountProfileAsync(_firstName.Text.Trim(), _lastName.Text.Trim());
                var saved = J.Dict(result["profile"]);
                _firstName.Text = J.Str(saved, "first_name"); _lastName.Text = J.Str(saved, "last_name");
                SetStatus(_profileStatus, "Profil enregistré.");
            }
            catch (Exception ex) { SetStatus(_profileStatus, "Enregistrement impossible : " + ex.Message, true); }
            finally { saveProfile.IsEnabled = true; }
        };
        profile.Children.Add(saveProfile); profile.Children.Add(_profileStatus);
        UiKit.SetCardContent(profileCard, profile); root.Children.Add(profileCard);

        var passwordCard = UiKit.Card(15);
        var password = new StackPanel { Spacing = 10 };
        password.Children.Add(Title("Mot de passe"));
        password.Children.Add(new TextBlock { Text = "Le mot de passe actuel est vérifié par le service de connexion. Il n’est pas enregistré dans l’application.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        password.Children.Add(_currentPassword); password.Children.Add(_newPassword); password.Children.Add(_confirmPassword);
        var savePassword = new Button { Content = "Changer le mot de passe" };
        savePassword.Click += async (_, _) =>
        {
            _error.IsOpen = false;
            if (_newPassword.Password.Length < 8 || _newPassword.Password.Length > 200)
            { SetStatus(_passwordStatus, "Le nouveau mot de passe doit contenir 8 à 200 caractères.", true); return; }
            if (_newPassword.Password != _confirmPassword.Password)
            { SetStatus(_passwordStatus, "La confirmation ne correspond pas.", true); return; }
            savePassword.IsEnabled = false; SetStatus(_passwordStatus, "Vérification en cours…");
            try
            {
                var result = await Api.ChangeAccountPasswordAsync(_currentPassword.Password, _newPassword.Password);
                if (!J.Bool(result, "changed")) throw new InvalidOperationException("Le changement de mot de passe n’a pas été confirmé.");
                _currentPassword.Password = ""; _newPassword.Password = ""; _confirmPassword.Password = "";
                if (J.Bool(result, "revocationPending"))
                    SetStatus(_passwordStatus, "Mot de passe changé. Déconnecte les autres appareils depuis les réglages de sécurité.", true);
                else
                {
                    SetStatus(_passwordStatus, "Mot de passe changé. Reconnecte-toi avec le nouveau mot de passe.");
                    Auth.SignOut();
                }
            }
            catch (Exception ex) { SetStatus(_passwordStatus, PasswordError(ex.Message), true); }
            finally { savePassword.IsEnabled = true; }
        };
        password.Children.Add(savePassword); password.Children.Add(_passwordStatus);
        UiKit.SetCardContent(passwordCard, password); root.Children.Add(passwordCard);

        var notificationCard = UiKit.Card(15);
        var notification = new StackPanel { Spacing = 9 };
        var notificationHeader = new Grid();
        notificationHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        notificationHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        notificationHeader.Children.Add(Title("Notifications Lumaris"));
        _readAll.Click += async (_, _) => await MutateNotificationsAsync(null, readAll: true, delete: false);
        Grid.SetColumn(_readAll, 1); notificationHeader.Children.Add(_readAll);
        notification.Children.Add(notificationHeader); notification.Children.Add(_notificationStatus); notification.Children.Add(_notifications);
        UiKit.SetCardContent(notificationCard, notification); root.Children.Add(notificationCard);

        var loginsCard = UiKit.Card(15);
        var logins = new StackPanel { Spacing = 9 };
        logins.Children.Add(Title("Connexions récentes"));
        logins.Children.Add(new TextBlock { Text = "L’historique montre uniquement le type d’accès et sa date. Aucune adresse IP n’est affichée ici.", FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
        logins.Children.Add(_loginStatus); logins.Children.Add(_logins);
        _moreLogins.Click += async (_, _) => await LoadLoginsAsync(append: true);
        logins.Children.Add(_moreLogins);
        UiKit.SetCardContent(loginsCard, logins); root.Children.Add(loginsCard);

        Loaded += async (_, _) => await LoadAsync();
    }

    private static TextBlock Title(string text) => new()
    {
        Text = text, FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText,
    };

    private static void SetStatus(TextBlock field, string text, bool error = false)
    {
        field.Text = text;
        field.Foreground = error ? new SolidColorBrush(Color.FromArgb(255, 0xFF, 0x9B, 0x86)) : UiKit.SecondaryText;
    }

    private async Task LoadAsync()
    {
        try
        {
            var data = await Api.AccountAsync();
            var profile = J.Dict(data["profile"]);
            _firstName.Text = J.Str(profile, "first_name"); _lastName.Text = J.Str(profile, "last_name");
            RenderNotifications(J.Objects(data["notifications"]), J.Int(data, "unread"));
            SetStatus(_profileStatus, "");
        }
        catch (Exception ex)
        {
            _error.IsOpen = true; _error.Message = "Compte indisponible : " + ex.Message;
        }
        await LoadLoginsAsync(append: false);
    }

    private void RenderNotifications(List<JsonObject> rows, int unread)
    {
        _notifications.Children.Clear();
        _readAll.IsEnabled = unread > 0;
        if (rows.Count == 0)
        {
            _notifications.Children.Add(UiKit.EmptyState("Aucune notification", "Les notifications du compte Lumaris apparaîtront ici."));
            return;
        }
        foreach (var row in rows)
        {
            var id = J.Str(row, "id");
            var card = UiKit.Card(10);
            var content = new Grid { ColumnSpacing = 10 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var message = new StackPanel { Spacing = 3 };
            message.Children.Add(new TextBlock { Text = J.Str(row, "title"), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = UiKit.PrimaryText, TextWrapping = TextWrapping.Wrap });
            if (J.Str(row, "body") is { Length: > 0 } body)
                message.Children.Add(new TextBlock { Text = body, FontSize = 12, Foreground = UiKit.SecondaryText, TextWrapping = TextWrapping.Wrap });
            var date = FormatDate(J.Str(row, "created_at"));
            if (date.Length > 0) message.Children.Add(new TextBlock { Text = date, FontSize = 10, Foreground = UiKit.SecondaryText });
            if (!J.Bool(row, "read")) message.Children.Add(new TextBlock { Text = "Non lue", FontSize = 10, Foreground = UiKit.Accent });
            content.Children.Add(message);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            if (!J.Bool(row, "read"))
            {
                var read = new Button { Content = "Lu", FontSize = 11 };
                read.Click += async (_, _) => await MutateNotificationsAsync(id, readAll: false, delete: false);
                buttons.Children.Add(read);
            }
            var delete = new Button { Content = "Supprimer", FontSize = 11 };
            delete.Click += async (_, _) => await MutateNotificationsAsync(id, readAll: false, delete: true);
            buttons.Children.Add(delete); Grid.SetColumn(buttons, 1); content.Children.Add(buttons);
            UiKit.SetCardContent(card, content); _notifications.Children.Add(card);
        }
    }

    private async Task MutateNotificationsAsync(string? id, bool readAll, bool delete)
    {
        try
        {
            var result = await Api.AccountNotificationAsync(delete ? "delete" : "read", id, readAll);
            RenderNotifications(J.Objects(result["notifications"]), J.Int(result, "unread"));
            SetStatus(_notificationStatus, "");
        }
        catch (Exception ex) { SetStatus(_notificationStatus, "Action impossible : " + ex.Message, true); }
    }

    private async Task LoadLoginsAsync(bool append)
    {
        if (_loginLoading) return;
        if (append && (!_hasMoreLogins || _loginCursor == null)) return;
        _loginLoading = true; _moreLogins.IsEnabled = false; SetStatus(_loginStatus, "Chargement…");
        if (!append) { _loginCursor = null; _hasMoreLogins = false; _logins.Children.Clear(); }
        try
        {
            var result = await Api.AccountLoginsAsync(append ? _loginCursor : null, 20);
            var entries = J.Objects(result["logins"]);
            if (!append && entries.Count == 0)
                _logins.Children.Add(UiKit.EmptyState("Aucune connexion récente", "Les nouvelles connexions apparaîtront ici."));
            foreach (var item in entries)
            {
                var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(10, 7, 10, 7) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var channel = J.Str(item, "channel") == "app" ? "Application Lumaris" : "Site Lumaris";
                row.Children.Add(new TextBlock { Text = channel, FontSize = 13, Foreground = UiKit.PrimaryText });
                var at = FormatDate(J.Str(item, "at"));
                var date = new TextBlock { Text = at, FontSize = 11, Foreground = UiKit.SecondaryText };
                Grid.SetColumn(date, 1); row.Children.Add(date);
                var card = UiKit.Card(8); UiKit.SetCardContent(card, row); _logins.Children.Add(card);
            }
            _loginCursor = J.OptStr(result, "nextCursor");
            _hasMoreLogins = J.Bool(result, "hasMore") && !string.IsNullOrEmpty(_loginCursor);
            _moreLogins.Visibility = _hasMoreLogins ? Visibility.Visible : Visibility.Collapsed;
            SetStatus(_loginStatus, "");
        }
        catch (Exception ex) { SetStatus(_loginStatus, "Historique indisponible : " + ex.Message, true); }
        finally { _loginLoading = false; _moreLogins.IsEnabled = true; }
    }

    private static string FormatDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var normalized = value.Contains('T') ? value : value.Replace(' ', 'T') + "Z";
        return DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToLocalTime().ToString("d MMM yyyy · HH:mm", CultureInfo.GetCultureInfo("fr-FR"))
            : value;
    }

    private static string PasswordError(string message) => message switch
    {
        "wrong_password" => "Le mot de passe actuel est incorrect.",
        "too_many_attempts" => "Trop de tentatives. Réessaie plus tard.",
        "invalid_new_password" => "Le nouveau mot de passe doit contenir 8 à 200 caractères.",
        "same_password" => "Le nouveau mot de passe doit être différent de l’actuel.",
        "missing_current_password" => "Saisis ton mot de passe actuel.",
        "auth_unavailable" => "Vérification indisponible. Réessaie plus tard.",
        "update_failed" => "Enregistrement du nouveau mot de passe impossible.",
        "updater_binding_missing" => "Le service de compte est momentanément indisponible.",
        _ => message,
    };
}
