using System.Windows;
using System.Windows.Media;

namespace Solaris.App.Services;

public static class ThemeService
{
    static readonly string[] BaseColors = { "FF7A1A", "F5B942", "F8C856", "FF8A1F", "FF6200", "FFE08A" };
    static readonly byte[] Alphas = { 0x00, 0x0A, 0x12, 0x1A, 0x1E, 0x20, 0x28, 0x33, 0x35,
        0x38, 0x44, 0x48, 0x4D, 0x50, 0x55, 0x66, 0x75, 0x88, 0x90, 0xFF };
    public static string CurrentHex { get; private set; } = AccentPreferences.DefaultHex;
    public static Color Gold => (Color)Application.Current.Resources["GoldColor"];
    public static event Action? Changed;

    public static T Bind<T>(T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex)!;
    static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));
    static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
    static LinearGradientBrush Gradient(Color a, Color b, Color? c = null)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        brush.GradientStops.Add(new GradientStop(a, 0));
        brush.GradientStops.Add(new GradientStop(b, c.HasValue ? 0.55 : 1));
        if (c is Color end) brush.GradientStops.Add(new GradientStop(end, 1));
        brush.Freeze();
        return brush;
    }

    public static void Apply(string hex)
    {
        if (!AccentPreferences.TryNormalize(hex, out string normalized)) normalized = AccentPreferences.DefaultHex;
        CurrentHex = normalized;
        var resources = Application.Current.Resources;
        Color primary = Parse(normalized[1..]);
        bool original = normalized == AccentPreferences.DefaultHex;
        Color white = Colors.White, black = Colors.Black;
        Color gold = original ? Parse("F5B942") : Mix(primary, white, 0.25);
        Color light = original ? Parse("F8C856") : Mix(primary, white, 0.38);
        Color middle = original ? Parse("FF8A1F") : Mix(primary, white, 0.08);
        Color dark = original ? Parse("FF6200") : Mix(primary, black, 0.22);
        Color pale = original ? Parse("FFE08A") : Mix(primary, white, 0.55);
        Color[] colors = { primary, gold, light, middle, dark, pale };
        for (int i = 0; i < BaseColors.Length; i++)
        {
            foreach (byte alpha in Alphas)
            {
                Color c = Color.FromArgb(alpha, colors[i].R, colors[i].G, colors[i].B);
                string suffix = alpha.ToString("X2") + BaseColors[i];
                resources["ThemeColor" + suffix] = c;
                resources["ThemeBrush" + suffix] = Brush(c);
            }
        }
        resources["AccentColor"] = primary;
        resources["GoldColor"] = gold;
        resources["Orange"] = Brush(primary);
        resources["Gold"] = Brush(gold);
        resources["Solar"] = Gradient(light, middle, dark);
        var soft = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        soft.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, primary.R, primary.G, primary.B), 0));
        soft.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, gold.R, gold.G, gold.B), 1));
        soft.Freeze();
        resources["SolarSoft"] = soft;
        resources["HeroFill"] = Gradient(original ? Parse("1E1712") : Mix(Parse("101015"), primary, 0.10),
            Parse("13131A"), Parse("101015"));
        double luminance = 0.2126 * primary.R + 0.7152 * primary.G + 0.0722 * primary.B;
        resources["OnAccent"] = Brush(luminance >= 125 ? Parse("0A0A0D") : white);
        Changed?.Invoke();
    }
}
