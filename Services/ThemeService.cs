using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Thème — miroir du Theme.swift / customization web : accent +
/// fond (dégradé linéaire/radial ou uni) appliqués à l'app.
public static class ThemeService
{
    public static Color Accent { get; private set; } = Color.FromArgb(255, 0, 0xD4, 0xFF);
    public static Color AccentStrong { get; private set; } = Color.FromArgb(255, 0x2B, 0x7F, 0xFF);

    /// Brush de fond custom ; null → Mica système (défaut Windows).
    public static Brush? BackgroundOverride { get; private set; }

    public static event EventHandler? Changed;

    public static void Apply(JsonObject settings)
    {
        if (settings.Count == 0) return;
        J.Hex(J.Str(settings, "background_color_1")) is { } c1 ? Accent = c1 : Accent = Color.FromArgb(255, 0, 0xD4, 0xFF);
        if (J.Hex(J.Str(settings, "background_color_2")) is { } c2) AccentStrong = c2;

        var type = J.Str(settings, "background_type");
        var style = J.Str(settings, "background_gradient_style");
        if (type.Length == 0) type = "gradient";
        if (style.Length == 0) style = "linear";

        if (type == "solid")
        {
            var solid = J.Hex(J.Str(settings, "background_solid_color"))
                        ?? Color.FromArgb(255, 0x08, 0x0F, 0x1A);
            BackgroundOverride = new SolidColorBrush(solid);
        }
        else
        {
            var mid = J.Hex(J.Str(settings, "background_color_3")) ?? Color.FromArgb(255, 0x8B, 0x5C, 0xF6);
            var end = AccentStrong;
            var stops = new GradientStopCollection
            {
                new() { Color = Accent, Offset = 0.0 },
                new() { Color = mid, Offset = 0.5 },
                new() { Color = end, Offset = 1.0 },
            };
            if (style == "radial")
                BackgroundOverride = new RadialGradientBrush { GradientStops = stops, Center = new Windows.Foundation.Point(0.5, 0.4), RadiusX = 0.9, RadiusY = 0.9 };
            else
            {
                var deg = float.TryParse(J.Str(settings, "background_gradient_orientation").TrimEnd("deg".ToCharArray()), out var d) ? d : 135f;
                var rad = deg * Math.PI / 180.0;
                var dx = Math.Sin(rad); var dy = -Math.Cos(rad);
                // Même calcul que le site : vecteur CSS (0deg = vers le haut)
                var brush = new LinearGradientBrush
                {
                    GradientStops = stops,
                    StartPoint = new Windows.Foundation.Point(0.5 - dx * 0.8, 0.5 - dy * 0.8),
                    EndPoint = new Windows.Foundation.Point(0.5 + dx * 0.8, 0.5 + dy * 0.8),
                };
                BackgroundOverride = brush;
            }
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// Applique l'accent dans les ressources de l'app (les pages l'utilisent
    /// via {ThemeResource AccentBrush}).
    public static void PushResources()
    {
        if (Application.Current?.Resources is { } res)
        {
            if (res.TryGetValue("AccentBrush", out var old) && old is SolidColorBrush ob) { }
            res["AccentBrush"] = new SolidColorBrush(Accent);
            res["AccentStrongBrush"] = new SolidColorBrush(AccentStrong);
        }
    }
}
