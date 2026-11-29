using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;
using Lumaris.Services;

namespace Lumaris.Views;

/// Websites — miroir de WebsitesView.swift : grille + favicons Google,
/// ajout/édition/suppression, ouverture navigateur.
public sealed class WebsitesPage : LumarisPage
{
    private List<JsonObject> _websites = new();
    private readonly InfoBar _error;
    private readonly ItemsRepeater _grid;

    public WebsitesPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Websites", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        var addBtn = new Button { Content = "+", FontSize = 20, Width = 44, Height = 44, CornerRadius = new CornerRadius(22), VerticalAlignment = VerticalAlignment.Top };
        addBtn.Click += async (_, _) => await ShowFormAsync(null);
        Grid.SetColumn(addBtn, 1); header.Children.Add(addBtn);
        root.Children.Add(header);

        _error = UiKit.ErrorBar(null); root.Children.Add(_error);

        _grid = new ItemsRepeater
        {
            Layout = new WrapLayout { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 4 },
            ItemTemplate = new FuncDataTemplate<JsonObject>((w, _) => WebsiteCard(w)),
        };
        root.Children.Add(_grid);

        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try { _websites = await Api.WebsitesAsync(); }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        _grid.ItemsSource = _websites;
    }

    private Border WebsiteCard(JsonObject w)
    {
        var name = J.Str(w, "name");
        var url = J.Str(w, "url");
        var card = UiKit.Card(16);
        var sp = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };

        // Favicon Google + glyphe globe en dessous (fallback si image KO).
        var iconHost = new Grid { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center };
        iconHost.Children.Add(new FontIcon { Glyph = "\uE774", FontSize = 30, Foreground = UiKit.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var host = hostOf(url);
        if (host.Length > 0)
        {
            try
            {
                var img = new Image
                {
                    Width = 36, Height = 36,
                    Source = new BitmapImage(new Uri($"https://www.google.com/s2/favicons?domain={host}&sz=64")),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                };
                iconHost.Children.Add(img);
            }
            catch { }
        }
        sp.Children.Add(iconHost);
        sp.Children.Add(new TextBlock
        {
            Text = name.Length == 0 ? url : name,
            FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = UiKit.PrimaryText, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140,
            TextAlignment = TextAlignment.Center,
        });
        UiKit.SetCardContent(card, sp);
        ((FrameworkElement)card).Width = 150;

        card.PointerPressed += async (_, _) =>
        {
            var u = url.StartsWith("http") ? url : $"https://{url}";
            try { await Launcher.LaunchUriAsync(new Uri(u)); }
            catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        };

        // Menu contextuel ⋯ → modifier / supprimer
        var menu = new MenuFlyout();
        var edit = new MenuFlyoutItem { Text = "Modifier" };
        edit.Click += async (_, _) => await ShowFormAsync(w);
        var del = new MenuFlyoutItem { Text = "Supprimer" };
        del.Click += async (_, _) => await DeleteAsync(name);
        menu.Items.Add(edit); menu.Items.Add(del);
        card.ContextFlyout = menu;

        return card;
    }

    private static string HostOf(string url)
    {
        try
        {
            var u = url.StartsWith("http") ? url : $"https://{url}";
            return new Uri(u).Host;
        }
        catch { return ""; }
    }

    private string hostOf(string url) => HostOf(url);

    private async Task DeleteAsync(string name)
    {
        try
        {
            await Api.WebsiteDeleteAsync(name);
            _websites = await Api.WebsitesAsync();
        }
        catch (Exception ex) { _error.IsOpen = true; _error.Message = ex.Message; }
        _grid.ItemsSource = _websites;
    }

    private async Task ShowFormAsync(JsonObject? existing)
    {
        var isNew = existing == null;
        var nameBox = new TextBox { Header = "Nom", Text = isNew ? "" : J.Str(existing, "name") };
        var urlBox = new TextBox { Header = "URL (ex. https://exemple.com)", Text = isNew ? "" : J.Str(existing, "url") };
        var error = UiKit.ErrorBar(null);
        var dlg = new ContentDialog
        {
            Title = isNew ? "Ajouter un website" : $"Modifier {J.Str(existing, "name")}",
            PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
            Content = new StackPanel { Spacing = 10, MinWidth = 400, Children = { nameBox, urlBox, error } },
        };
        dlg.PrimaryButtonClick += async (_, args) =>
        {
            var n = nameBox.Text.Trim(); var u = urlBox.Text.Trim();
            if (n.Length == 0 || u.Length == 0) { args.Cancel = true; error.IsOpen = true; error.Message = "Nom et URL requis."; return; }
            args.Cancel = true;
            try
            {
                if (isNew) _websites = await Api.WebsiteAddAsync(n, u);
                else _websites = await Api.WebsiteUpdateAsync(J.Str(existing, "name"), n, u);
                _grid.ItemsSource = _websites;
                dlg.Hide();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dlg.ShowAsync();
    }
}
