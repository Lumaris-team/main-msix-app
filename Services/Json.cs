using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Helpers JSON — miroir de J.str/int/bool/date dans JSON.swift.
/// Les lignes D1 arrivent en JsonObject avec des types mixtes.
public static class J
{
    public static string Str(JsonNode? node, string key) =>
        node?[key] switch
        {
            JsonValue v => v.ToString().Trim('"'),
            _ => ""
        };

    /// Reads both current D1 setting entries ({ value, default_light, ... })
    /// and legacy flat customization keys.
    public static string SettingStr(JsonObject? settings, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (settings?[key] is JsonObject entry)
            {
                var nested = Str(entry, "value");
                if (nested.Length > 0) return nested;
            }
            else if (settings?[key] is JsonValue scalar)
            {
                var value = scalar.ToString().Trim('"');
                if (value.Length > 0) return value;
            }
        }
        return "";
    }

    public static string? OptStr(JsonNode? node, string key)
    {
        var s = Str(node, key);
        return s.Length == 0 ? null : s;
    }

    public static int Int(JsonNode? node, string key)
    {
        var el = node?[key];
        if (el is not JsonValue v) return 0;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return (int)l;
        if (v.TryGetValue<double>(out var d)) return (int)d;
        return int.TryParse(Str(node, key), out var p) ? p : 0;
    }

    public static bool Bool(JsonNode? node, string key)
    {
        var el = node?[key];
        if (el is not JsonValue v) return false;
        if (v.TryGetValue<bool>(out var b)) return b;
        var s = Str(node, key);
        return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    /// Parse les dates ISO-8601 des workers (yyyy-MM-dd, yyyy-MM-ddTHH:mm:ss…).
    public static DateTime? Date(JsonNode? node, string key)
    {
        var s = Str(node, key);
        if (s.Length == 0) return null;
        string[] formats =
        {
            "yyyy-MM-dd'T'HH:mm:ss.fffzzz", "yyyy-MM-dd'T'HH:mm:sszzz",
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", "yyyy-MM-dd'T'HH:mm:ss'Z'",
            "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd"
        };
        foreach (var f in formats)
            if (DateTime.TryParseExact(s, f, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d))
                return d;
        return DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var d2) ? d2 : null;
    }

    /// Repeat rows (repeat_tasks/repeat_events) have no is_done column: done
    /// state is tracked per occurrence in done_dates, next_date = nearest
    /// pending occurrence. A repeat row counts as done only when none remains.
    public static bool RowDone(JsonObject row, string table) =>
        table.Contains("repeat") ? Str(row, "next_date").Length == 0 : Bool(row, "is_done");

    /// Display/sort date: repeat rows surface their next pending occurrence
    /// rather than the (possibly old) remind_date anchor.
    public static DateTime? RowDate(JsonObject row, string table)
    {
        if (table.Contains("repeat") && Date(row, "next_date") is { } nd) return nd;
        return Date(row, "remind_date");
    }

    /// Local "yyyy-MM-dd" — sent with toggles so recurring occurrences resolve
    /// against the user's day, not UTC.
    public static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

    public static List<JsonObject> Objects(JsonNode? node) =>
        node is JsonArray arr
            ? arr.OfType<JsonObject>().ToList()
            : new List<JsonObject>();

    public static List<JsonNode> AsArray(JsonNode? node) =>
        node is JsonArray arr ? arr.ToList() : new List<JsonNode>();

    public static JsonObject Dict(JsonNode? node) =>
        node as JsonObject ?? new JsonObject();

    public static string FmtDate(DateTime? d) =>
        d?.ToString("d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) ?? "—";

    /// Estimated work time stored in minutes (may exceed 60).
    public static string FmtDuration(int minutes)
    {
        if (minutes <= 0) return "";
        var h = minutes / 60; var m = minutes % 60;
        if (h > 0 && m > 0) return $"{h}h{m:00}";
        if (h > 0) return $"{h}h";
        return $"{m} min";
    }

    public static string FmtDateTime(DateTime? d) =>
        d?.ToString("d MMM yyyy HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) ?? "—";

    public static string FmtDayTitle(DateTime d)
    {
        var today = DateTime.Today;
        if (d.Date == today) return "Aujourd'hui";
        if (d.Date == today.AddDays(1)) return "Demain";
        return char.ToUpper(d.ToString("dddd d MMMM",
            System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))[0]) +
            d.ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))[1..];
    }

    /// Couleur #RRGGBB → Color WinUI.
    public static Microsoft.UI.Color? Hex(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var h = s.Trim().TrimStart('#');
        if (h.Length != 6 || !uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out var v))
            return null;
        return Microsoft.UI.Color.FromArgb(255,
            (byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF));
    }
}
