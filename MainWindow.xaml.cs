using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Lumaris.Services;
using Lumaris.Views;

namespace Lumaris;

public sealed partial class MainWindow : Window
{
    private readonly AuthManager _auth;
    private readonly ApiClient _api;
    public readonly Store Store;
    public AuthManager Auth => _auth;
    public ApiClient Api => _api;

    private static readonly Dictionary<string, Type> Routes = new()
    {
        ["home"] = typeof(HomePage),
        ["tasks"] = typeof(TasksPage),
        ["subjects"] = typeof(SubjectsPage),
        ["timetable"] = typeof(TimetablePage),
        ["ai"] = typeof(AiPage),
        ["files"] = typeof(FilesPage),
        ["websites"] = typeof(WebsitesPage),
        ["tools"] = typeof(ToolsPage),
        ["settings"] = typeof(SettingsPage),
        ["login"] = typeof(LoginPage),
    };

    public MainWindow()
    {
        InitializeComponent();

        // Mica natif Windows — le « Liquid Glass » de l'OS.
        ExtendsContentIntoTitleBar = true;
        SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };

        Title = "Lumaris";

        _auth = new AuthManager();
        _api = new ApiClient(_auth);
        Store = new Store(_api);

        ApplyChrome();
        ThemeService.Changed += (_, _) => ApplyChrome();
        _auth.SessionChanged += (_, _) => DispatcherQueue.TryEnqueue(ShowAuthGate);
        ShowAuthGate();
    }

    /// Fond : Mica système par défaut, dégradé/uni custom si la
    /// personnalisation du compte l'exige (comme le web).
    private void ApplyChrome()
    {
        if (ThemeService.BackgroundOverride is { } brush)
        {
            SystemBackdrop = null;
            Nav.Background = brush;
        }
        else
        {
            Nav.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
        }
        ThemeService.PushResources();
    }

    private void ShowAuthGate()
    {
        if (_auth.IsAuthenticated)
        {
            NavigateTo("home");
            _ = Store.LoadAllAsync();
        }
        else
        {
            ContentFrame.Navigate(typeof(LoginPage));
        }
    }

    /// Appelé par LoginPage après une connexion réussie.
    public void OnLoginSuccess() => ShowAuthGate();

    public void NavigateTo(string? route)
    {
        var raw = route ?? "home";
        var query = raw.Contains('?') ? raw[(raw.IndexOf('?') + 1)..] : "";
        var section = raw.Split('?')[0].Trim('/');
        if (section == "logout") { _auth.SignOut(); return; }

        if (section == "tasks" && query.Contains("new=1"))
            Views.TasksPage.PendingNewTask = true;
        if (section == "tasks" && query.Contains("filter=0"))
            Views.TasksPage.PendingFilter = 0;

        if (!Routes.TryGetValue(section, out var type)) { section = "home"; type = typeof(HomePage); }

        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
            item.IsSelected = item.Tag as string == section;

        if (!_auth.IsAuthenticated)
        {
            ContentFrame.Navigate(typeof(LoginPage));
            return;
        }
        ContentFrame.Navigate(type, null, UiKit.ReduceMotion
            ? new SuppressNavigationTransitionInfo()
            : new EntranceNavigationTransitionInfo());
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag })
            NavigateTo(tag);
    }
}
