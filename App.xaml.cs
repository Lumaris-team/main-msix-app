using Microsoft.UI.Xaml;
using Windows.ApplicationModel.Activation;
using Windows.UI.StartScreen;

namespace Lumaris;

public partial class App : Application
{
    private Window? _window;
    public static App Instance => (App)Current;
    public static MainWindow? MainWindowInstance { get; private set; }

    /// Route demandée par un deep-link protocol (lumaris://...) ou un raccourci.
    public static string? PendingRoute { get; set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            System.Diagnostics.Debug.WriteLine($"Lumaris unhandled: {e.Exception}");
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Les JumpListItem passent leur argument en ligne de commande.
        var arg = args.Arguments ?? "";
        if (arg.StartsWith("lumaris://"))
            PendingRoute = arg["lumaris://".Length..].Trim('/');

        _window = new MainWindow();
        MainWindowInstance = (MainWindow)_window;
        _window.Activate();
        if (PendingRoute != null)
            MainWindowInstance.NavigateTo(PendingRoute);
        SetupJumpList();
    }

    /// Activation via le protocole lumaris://<route> (MSIX protocol extension)
    /// alors que l'app tourne déjà.
    protected override void OnActivated(IActivatedEventArgs args)
    {
        if (args.Kind == ActivationKind.Protocol)
        {
            var uri = (args as ProtocolActivatedEventArgs)?.Uri?.AbsoluteUri ?? "";
            var route = uri.Replace("lumaris://", "").Trim('/');
            PendingRoute = string.IsNullOrEmpty(route) ? null : route;
            MainWindowInstance?.NavigateTo(PendingRoute);
            MainWindowInstance?.Activate();
        }
    }

    /// Jump list de la barre des tâches / menu contextuel de l'icône —
    /// équivalent des app shortcuts iOS/Android.
    private static void SetupJumpList()
    {
        try
        {
            var jumpList = JumpList.GetForCurrentApp();
            jumpList.Items.Clear();
            string[] defs =
            {
                "lumaris://tasks_today|Tâches du jour",
                "lumaris://tasks?new=1|Nouvelle tâche",
                "lumaris://timetable|Planning",
                "lumaris://ai|Intelligence IA",
                "lumaris://files|Fichiers",
                "lumaris://tools|Outils",
            };
            foreach (var d in defs)
            {
                var parts = d.Split('|', 2);
                jumpList.Items.Add(JumpListItem.CreateWithArguments(parts[0], parts[1]));
            }
            jumpList.CommitAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"JumpList failed: {ex.Message}");
        }
    }
}
