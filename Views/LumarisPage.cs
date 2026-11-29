using Microsoft.UI.Xaml.Controls;
using Lumaris.Services;

namespace Lumaris.Views;

/// Base des pages authentifiées — accès direct au Store/Api/Auth
/// portés par MainWindow.
public abstract class LumarisPage : Page
{
    protected Store Store => ((MainWindow)App.MainWindowInstance!).Store;
    protected ApiClient Api => ((MainWindow)App.MainWindowInstance!).Api;
    protected AuthManager Auth => ((MainWindow)App.MainWindowInstance!).Auth;

    /// Exécute un appel API en gérant le loader + l'erreur.
    protected async Task RunAsync(Func<Task> work, Action<string>? onError = null)
    {
        try { await work(); }
        catch (ApiClient.APIError e) { onError?.Invoke(e.Message); }
        catch (Exception e) { onError?.Invoke(e.Message); }
    }
}
