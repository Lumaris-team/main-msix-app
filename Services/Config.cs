using System.Net;

namespace Lumaris.Services;

/// Endpoints workers — miroir de Config.swift / account-runtime.js :
/// https://<service>-client-worker.<username>-cloudflare-account.workers.dev
public static class Config
{
    public const string SiteBase = "https://lumaris.fr.eu.org";

    /// Clé partagée qui dispense du widget Turnstile à la connexion —
    /// vérifiée côté serveur contre le secret APP_LOGIN_KEY.
    public const string AppLoginKey = "30c00ab9828a385e3ba658d6c1584dfb9ebed434a652eebe";

    private static string Enc(string username) =>
        WebUtility.UrlEncode(username).Replace("+", "%20");

    public static string AuthWorkerBase(string username) =>
        $"https://authentication-client-worker.{Enc(username)}-cloudflare-account.workers.dev";

    public static string MainWorkerBase(string username) =>
        $"https://main-client-worker.{Enc(username)}-cloudflare-account.workers.dev";

    public static string LumaQuizWorkerBase(string username) =>
        $"https://lumaquiz-client-worker.{Enc(username)}-cloudflare-account.workers.dev";
}
