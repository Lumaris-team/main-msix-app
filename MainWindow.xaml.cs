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
        ["parent"] = typeof(ParentPage),
        ["tasks"] = typeof(TasksPage),
        ["subjects"] = typeof(SubjectsPage),
        ["timetable"] = typeof(TimetablePage),
        ["ai"] = typeof(AiPage),
        ["school"] = typeof(SchoolPage),
        ["luma"] = typeof(LumaPage),
        ["lumaquiz"] = typeof(LumaQuizPage),
        ["files"] = typeof(FilesPage),
        ["websites"] = typeof(WebsitesPage),
        ["tools"] = typeof(ToolsPage),
        ["graph"] = typeof(GraphPage),
        ["account"] = typeof(AccountPage),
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
        _auth.SessionChanged += (_, session) => DispatcherQueue.TryEnqueue(() =>
        {
            if (session == null) { SetStudentNavigation(); ContentFrame.Navigate(typeof(LoginPage)); }
            else if (ContentFrame.Content is LoginPage) ShowAuthGate();
        });
        ShowAuthGate();
    }

    /// Fond : Mica système par défaut, dégradé/uni custom si la
    /// personnalisation du compte l'exige (comme le web).
    private void ApplyChrome()
    {
        ThemeBackground.Children.Clear();
        if (ThemeService.BackgroundLayers is { Count: > 0 } layers)
        {
            ThemeBackground.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            foreach (var brush in layers)
                ThemeBackground.Children.Add(new Microsoft.UI.Xaml.Controls.Border { Background = brush });
            SystemBackdrop = null;
            Nav.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        else
        {
            ThemeBackground.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            Nav.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
        }
        ThemeService.PushResources();
    }

    private void ShowAuthGate()
    {
        if (_auth.IsAuthenticated)
        {
            if (_auth.Session?.IsParent == true)
            {
                // Parent pages own their three read-only sections. Hide the
                // student navigation pane (including account/settings).
                SetParentNavigation();
                NavigateTo("parent");
            }
            else
            {
                SetStudentNavigation();
                NavigateTo("home");
                _ = Store.LoadAllAsync();
            }
        }
        else
        {
            SetStudentNavigation();
            ContentFrame.Navigate(typeof(LoginPage));
        }
    }

    private void SetParentNavigation()
    {
        // ParentPage owns the only three destinations it exposes. Hide every
        // student navigation item as well as the footer (account/settings),
        // otherwise WinUI's LeftMinimal mode would still leave an icon rail.
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>()
            .Concat(Nav.FooterMenuItems.OfType<NavigationViewItem>()))
            item.Visibility = Visibility.Collapsed;
        Nav.IsPaneOpen = false;
        Nav.IsPaneToggleButtonVisible = false;
        Nav.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
    }

    private void SetStudentNavigation()
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>()
            .Concat(Nav.FooterMenuItems.OfType<NavigationViewItem>()))
            item.Visibility = Visibility.Visible;
        Nav.IsPaneToggleButtonVisible = true;
        Nav.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
    }

    /// Appelé par LoginPage après une connexion réussie.
    public void OnLoginSuccess()
    {
        if (ContentFrame.Content is LoginPage) ShowAuthGate();
    }

    public void NavigateTo(string? route)
    {
        var raw = route ?? "home";
        var query = raw.Contains('?') ? raw[(raw.IndexOf('?') + 1)..] : "";
        var section = raw.Split('?')[0].Trim('/');
        if (section == "logout") { _auth.SignOut(); return; }
        if (_auth.Session?.IsParent == true && section != "parent")
        {
            section = "parent";
            query = "";
        }
        if (section == "tasks_today") { section = "tasks"; query = "filter=0"; }

        if (section == "tasks" && query.Contains("new=1"))
            Views.TasksPage.PendingNewTask = true;
        if (section == "tasks" && query.Contains("filter=0"))
            Views.TasksPage.PendingFilter = 0;

        if (!Routes.TryGetValue(section, out var type)) { section = "home"; type = typeof(HomePage); }

        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>().Concat(Nav.FooterMenuItems.OfType<NavigationViewItem>()))
            item.IsSelected = item.Tag as string == section;

        if (!_auth.IsAuthenticated && section != "lumaquiz")
        {
            ContentFrame.Navigate(typeof(LoginPage));
            return;
        }
        ContentFrame.Navigate(type, section == "lumaquiz" ? query : null, UiKit.ReduceMotion
            ? new SuppressNavigationTransitionInfo()
            : new EntranceNavigationTransitionInfo());
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag })
            NavigateTo(tag);
    }
}
