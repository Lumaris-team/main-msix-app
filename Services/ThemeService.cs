using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using System.Text.Json.Nodes;

namespace Lumaris.Services;

/// Thème — miroir du Theme.swift / customization web :
/// fond (dégradé linéaire/radial/diffus ou uni) appliqué à l'app.
public static class ThemeService
{
    public static Color Accent { get; private set; } = Color.FromArgb(255, 0, 0xD4, 0xFF);
    public static Color AccentStrong { get; private set; } = Color.FromArgb(255, 0x2B, 0x7F, 0xFF);

    /// Calques de fond custom ; null → Mica système (défaut Windows).
    public static IReadOnlyList<Brush>? BackgroundLayers { get; private set; }

    public static event EventHandler? Changed;

    public static void Apply(JsonObject settings)
    {
        if (settings.Count == 0) return;

        var type = J.SettingStr(settings, "background_type");
        var style = J.SettingStr(settings, "gradient_style", "background_gradient_style");
        if (type.Length == 0) type = "gradient";
        if (style.Length == 0) style = "diffuse";

        if (type == "solid")
        {
            var solid = J.Hex(J.SettingStr(settings, "solid_color", "background_solid_color"))
                        ?? Color.FromArgb(255, 0x04, 0x07, 0x0F);
            BackgroundLayers = [new SolidColorBrush(solid)];
        }
        else
        {
            var baseColor = J.Hex(J.SettingStr(settings, "color1", "background_color_1")) ?? Color.FromArgb(255, 0x04, 0x07, 0x0F);
            var mid = J.Hex(J.SettingStr(settings, "color2", "background_color_2")) ?? Color.FromArgb(255, 0x0B, 0x25, 0x40);
            var end = J.Hex(J.SettingStr(settings, "color3", "background_color_3")) ?? Color.FromArgb(255, 0x1B, 0x4E, 0x8C);
            if (style == "diffuse")
            {
                BackgroundLayers =
                [
                    new SolidColorBrush(baseColor),
                    Halo(mid, 122, new Windows.Foundation.Point(0.12, 0.16), 0.72, 0.72),
                    Halo(end, 97, new Windows.Foundation.Point(0.86, 0.22), 0.66, 0.66),
                    Halo(mid, 77, new Windows.Foundation.Point(0.57, 0.94), 0.68, 0.68),
                    Halo(end, 51, new Windows.Foundation.Point(0.06, 0.76), 0.54, 0.54),
                ];
                Changed?.Invoke(null, EventArgs.Empty);
                return;
            }
            var stops = new GradientStopCollection
            {
                new() { Color = baseColor, Offset = 0.0 },
                new() { Color = mid, Offset = 0.5 },
                new() { Color = end, Offset = 1.0 },
            };
            if (style == "radial")
                BackgroundLayers = [new RadialGradientBrush { GradientStops = stops, Center = new Windows.Foundation.Point(0.5, 0.4), RadiusX = 0.9, RadiusY = 0.9 }];
            else
            {
                var deg = float.TryParse(J.SettingStr(settings, "gradient_orientation", "background_gradient_orientation").TrimEnd("deg".ToCharArray()), out var d) ? d : 135f;
                var rad = deg * Math.PI / 180.0;
                var dx = Math.Sin(rad); var dy = -Math.Cos(rad);
                // Même calcul que le site : vecteur CSS (0deg = vers le haut)
                var brush = new LinearGradientBrush
                {
                    GradientStops = stops,
                    StartPoint = new Windows.Foundation.Point(0.5 - dx * 0.8, 0.5 - dy * 0.8),
                    EndPoint = new Windows.Foundation.Point(0.5 + dx * 0.8, 0.5 + dy * 0.8),
                };
                BackgroundLayers = [brush];
            }
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static RadialGradientBrush Halo(Color color, byte alpha, Windows.Foundation.Point center, double radiusX, double radiusY)
    {
        var soft = Color.FromArgb((byte)(alpha * 0.3), color.R, color.G, color.B);
        return new RadialGradientBrush
        {
            Center = center,
            GradientOrigin = center,
            RadiusX = radiusX,
            RadiusY = radiusY,
            GradientStops = new GradientStopCollection
            {
                new() { Color = Color.FromArgb(alpha, color.R, color.G, color.B), Offset = 0.0 },
                new() { Color = soft, Offset = 0.42 },
                new() { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1.0 },
            },
        };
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
