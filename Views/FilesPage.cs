using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Lumaris.Services;

namespace Lumaris.Views;

/// Fichiers — navigateur MEGA via /api/files/* : breadcrumb, dossiers,
/// fichiers (taille/date), ouverture via URL publique, suppression.
public sealed class FilesPage : LumarisPage
{
    private readonly List<string> _path = new();
    private List<ApiClient.FileItem> _folders = new();
    private List<ApiClient.FileItem> _files = new();
    private bool _loading;
    private string? _error;

    private readonly StackPanel _list;
    private readonly StackPanel _crumbs;
    private readonly InfoBar _errorBar;
    private readonly ProgressRing _ring;

    public FilesPage()
    {
        var root = new StackPanel { Padding = new Thickness(20, 12, 20, 12), Spacing = 10 };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Content = scroll;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Fichiers", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = UiKit.PrimaryText });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var upload = new Button { Content = "Téléverser", Padding = new Thickness(10, 7, 10, 7) };
        upload.Click += async (_, _) => await UploadAsync();
        actions.Children.Add(upload);
        var folder = new Button { Content = "Nouveau dossier", Padding = new Thickness(10, 7, 10, 7) };
        folder.Click += async (_, _) => await CreateFolderAsync();
        actions.Children.Add(folder);
        var refresh = new Button { Content = "↻", FontSize = 16, Width = 40, Height = 40, Padding = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Foreground = UiKit.SecondaryText };
        refresh.Click += async (_, _) => await LoadAsync();
        actions.Children.Add(refresh);
        Grid.SetColumn(actions, 1); header.Children.Add(actions);
        root.Children.Add(header);

        _crumbs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        root.Children.Add(_crumbs);

        _errorBar = UiKit.ErrorBar(null); root.Children.Add(_errorBar);

        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Visibility = Visibility.Collapsed };
        _ring = new ProgressRing { Width = 20, Height = 20, IsActive = true };
        statusRow.Children.Add(_ring);
        statusRow.Children.Add(new TextBlock { Text = "Chargement…", FontSize = 13, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
        statusRow.Tag = "status";
        root.Children.Add(statusRow);
        _statusRow = statusRow;

        _list = new StackPanel { Spacing = 6 };
        root.Children.Add(_list);

        Loaded += async (_, _) => await LoadAsync();
    }

    private StackPanel? _statusRow;
    private string CurrentPath => string.Join("/", _path);

    private void Rebuild()
    {
        // Breadcrumb
        _crumbs.Children.Clear();
        if (_path.Count > 0)
        {
            var home = Crumb("racine", () => { _path.Clear(); _ = LoadAsync(); });
            _crumbs.Children.Add(home);
            for (var i = 0; i < _path.Count; i++)
            {
                var idx = i;
                _crumbs.Children.Add(new TextBlock { Text = "›", FontSize = 12, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
                _crumbs.Children.Add(Crumb(_path[i], () => { _path.RemoveRange(idx + 1, _path.Count - idx - 1); _ = LoadAsync(); }));
            }
        }

        // Liste
        _list.Children.Clear();
        if (_loading && _folders.Count == 0 && _files.Count == 0)
        {
            _list.Children.Add(new ProgressRing { Width = 28, Height = 28, IsActive = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 0) });
            return;
        }
        if (_folders.Count == 0 && _files.Count == 0)
        {
            _list.Children.Add(UiKit.EmptyState("Dossier vide", _error ?? "Aucun fichier ici."));
            return;
        }
        foreach (var f in _folders)
        {
            var item = f;
            var card = FileCard(item, "📁", UiKit.Accent, null);
            card.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(card).Properties.IsRightButtonPressed) return;
                _path.Add(item.Name); _ = LoadAsync();
            };
            _list.Children.Add(card);
        }
        foreach (var f in _files)
        {
            var item = f;
            var del = new Button
            {
                Content = "🗑", FontSize = 12, Padding = new Thickness(8, 4, 8, 4),
                Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            del.PointerPressed += (_, e) => e.Handled = true;
            del.Click += async (_, _) => await DeleteAsync(item);
            var card = FileCard(item, IconFor(item.Name), UiKit.SecondaryText, "⬇", del);
            card.PointerPressed += async (_, e) =>
            {
                if (e.OriginalSource is Button) return;
                await OpenAsync(item);
            };
            _list.Children.Add(card);
        }
    }

    private Button Crumb(string title, Action action)
    {
        var b = new Button
        {
            Content = title, Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(12), FontSize = 12,
            Background = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
            Foreground = UiKit.PrimaryText,
        };
        b.Click += (_, _) => action();
        return b;
    }

    private Border FileCard(ApiClient.FileItem f, string icon, Brush tint, string? trailing, UIElement? action = null)
    {
        var card = UiKit.Card(10);
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (action != null) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = icon, FontSize = 20, Foreground = tint, VerticalAlignment = VerticalAlignment.Center });
        var body = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(new TextBlock { Text = f.Name, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = UiKit.PrimaryText, TextTrimming = TextTrimming.CharacterEllipsis });
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (!f.IsFolder && f.Size > 0)
            meta.Children.Add(new TextBlock { Text = UiKit.FormatSize(f.Size), FontSize = 11, Foreground = UiKit.SecondaryText });
        if (f.Modified.Length > 0)
            meta.Children.Add(new TextBlock { Text = f.Modified, FontSize = 11, Foreground = UiKit.SecondaryText });
        body.Children.Add(meta);
        Grid.SetColumn(body, 1); grid.Children.Add(body);
        var col = 2;
        if (trailing != null)
        {
            grid.Children.Add(new TextBlock { Text = trailing, FontSize = 14, Foreground = UiKit.SecondaryText, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(grid.Children[^1], col);
        }
        if (action != null)
        {
            Grid.SetColumn(action, col + (trailing != null ? 1 : 0));
            grid.Children.Add(action);
        }
        UiKit.SetCardContent(card, grid);
        var menu = new MenuFlyout();
        var rename = new MenuFlyoutItem { Text = "Renommer" };
        rename.Click += async (_, _) => await RenameAsync(f);
        menu.Items.Add(rename);
        card.ContextFlyout = menu;
        return card;
    }

    private static string IconFor(string name)
    {
        var ext = name.Contains('.') ? name[(name.LastIndexOf('.') + 1)..].ToLowerInvariant() : "";
        return ext switch
        {
            "pdf" => "📕", "png" or "jpg" or "jpeg" or "gif" or "webp" => "🖼",
            "mp4" or "mov" or "m4v" or "avi" => "🎬",
            "mp3" or "wav" or "m4a" or "flac" => "🎵",
            "zip" or "rar" or "7z" or "tar" or "gz" => "🗜",
            "doc" or "docx" or "txt" or "rtf" => "📝",
            "xls" or "xlsx" or "csv" => "📊",
            "ppt" or "pptx" => "📽",
            _ => "📄",
        };
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true; _error = null;
        _errorBar.IsOpen = false;
        if (_statusRow != null) _statusRow.Visibility = Visibility.Visible;
        Rebuild();
        try
        {
            var (files, folders) = await Api.FilesListAsync(CurrentPath);
            _files = files; _folders = folders;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _errorBar.IsOpen = true; _errorBar.Message = ex.Message;
        }
        finally
        {
            _loading = false;
            if (_statusRow != null) _statusRow.Visibility = Visibility.Collapsed;
            Rebuild();
        }
    }

    private async Task OpenAsync(ApiClient.FileItem f)
    {
        _errorBar.IsOpen = false;
        try
        {
            var url = await Api.FileDownloadUrlAsync(f.Path);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("Le lien du fichier n’est pas sécurisé.");
            await Launcher.LaunchUriAsync(uri);
        }
        catch (Exception ex) { _errorBar.IsOpen = true; _errorBar.Message = ex.Message; }
    }

    private async Task DeleteAsync(ApiClient.FileItem f)
    {
        var confirm = new ContentDialog
        {
            Title = "Supprimer ce fichier ?", Content = f.Name,
            PrimaryButtonText = "Supprimer", CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot,
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            await Api.FileDeleteAsync(f.Path);
            await LoadAsync();
        }
        catch (Exception ex) { _errorBar.IsOpen = true; _errorBar.Message = ex.Message; }
    }

    private async Task UploadAsync()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.FileTypeFilter.Add("*");
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            if (new FileInfo(file.Path).Length > 64L * 1024 * 1024)
                throw new InvalidOperationException("La limite d’envoi est de 64 Mo par fichier.");
            var relativePath = string.Join("/", _path.Append(file.Name));
            _errorBar.IsOpen = false;
            await Api.FileUploadAsync(file.Path, relativePath);
            await LoadAsync();
        }
        catch (Exception ex) { _errorBar.IsOpen = true; _errorBar.Message = ex.Message; }
    }

    private async Task CreateFolderAsync()
    {
        var nameBox = new TextBox { Header = "Nom du dossier", MaxLength = 120 };
        var error = UiKit.ErrorBar(null);
        var dialog = new ContentDialog
        {
            Title = "Nouveau dossier", Content = new StackPanel { Spacing = 8, MinWidth = 340, Children = { nameBox, error } },
            PrimaryButtonText = "Créer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            { args.Cancel = true; error.IsOpen = true; error.Message = "Saisis un nom de dossier valide."; return; }
            args.Cancel = true;
            try
            {
                var path = string.Join("/", _path.Append(name));
                await Api.FileCreateFolderAsync(path);
                dialog.Hide(); await LoadAsync();
            }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dialog.ShowAsync();
    }

    private async Task RenameAsync(ApiClient.FileItem file)
    {
        var nameBox = new TextBox { Header = "Nouveau nom", Text = file.Name, MaxLength = 255 };
        var error = UiKit.ErrorBar(null);
        var dialog = new ContentDialog
        {
            Title = "Renommer", Content = new StackPanel { Spacing = 8, MinWidth = 340, Children = { nameBox, error } },
            PrimaryButtonText = "Renommer", CloseButtonText = "Annuler", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            { args.Cancel = true; error.IsOpen = true; error.Message = "Saisis un nom de fichier valide."; return; }
            args.Cancel = true;
            try { await Api.FileRenameAsync(file.Path, name); dialog.Hide(); await LoadAsync(); }
            catch (Exception ex) { error.IsOpen = true; error.Message = ex.Message; }
        };
        await dialog.ShowAsync();
    }
}
