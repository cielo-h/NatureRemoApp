using System.Globalization;
using Windows.Storage;

namespace NatureRemoApp.Services;

/// <summary>Position and size of the window when it is in its normal (not maximized) state, in pixels.</summary>
public readonly record struct WindowPlacement(int X, int Y, int Width, int Height, bool Maximized);

/// <summary>App preferences stored in the app's local settings (packaged apps only).</summary>
public static class AppSettings
{
    private const string ThemeKey = "ThemeIndex";
    private const string WindowKey = "WindowPlacement";

    /// <summary>0 = follow the system, 1 = light, 2 = dark.</summary>
    public static int LoadThemeIndex()
    {
        try
        {
            return ApplicationData.Current.LocalSettings.Values[ThemeKey] is int i and >= 0 and <= 2 ? i : 0;
        }
        catch
        {
            return 0;
        }
    }

    public static void SaveThemeIndex(int index)
    {
        try
        {
            ApplicationData.Current.LocalSettings.Values[ThemeKey] = index;
        }
        catch
        {
            // Not being able to remember the theme must not break the app.
        }
    }

    public static WindowPlacement? LoadWindowPlacement()
    {
        try
        {
            if (ApplicationData.Current.LocalSettings.Values[WindowKey] is not string text) return null;

            var parts = text.Split(',');
            if (parts.Length != 5) return null;

            var ci = CultureInfo.InvariantCulture;
            if (int.TryParse(parts[0], NumberStyles.Integer, ci, out var x) &&
                int.TryParse(parts[1], NumberStyles.Integer, ci, out var y) &&
                int.TryParse(parts[2], NumberStyles.Integer, ci, out var w) &&
                int.TryParse(parts[3], NumberStyles.Integer, ci, out var h) &&
                bool.TryParse(parts[4], out var maximized) &&
                w > 0 && h > 0)
            {
                return new WindowPlacement(x, y, w, h, maximized);
            }
        }
        catch
        {
            // Fall through: use the default window size.
        }

        return null;
    }

    public static void SaveWindowPlacement(WindowPlacement p)
    {
        try
        {
            var ci = CultureInfo.InvariantCulture;
            ApplicationData.Current.LocalSettings.Values[WindowKey] =
                string.Join(',', p.X.ToString(ci), p.Y.ToString(ci), p.Width.ToString(ci), p.Height.ToString(ci), p.Maximized);
        }
        catch
        {
            // Not being able to remember the window must not break the app.
        }
    }
}
