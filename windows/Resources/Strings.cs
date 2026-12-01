using System.Globalization;
using System.Resources;

namespace Starsky.Desktop.Resources;

/// <summary>
/// Localised UI text from <c>Strings.resx</c> (English) and <c>Strings.nl.resx</c> (Dutch); the OS
/// display language picks the file. A missing key shows the key itself so gaps are visible, not blank.
/// </summary>
public static class Strings
{
    private static readonly ResourceManager Manager =
        new("Starsky.Desktop.Resources.Strings", typeof(Strings).Assembly);

    public static string Get(string key) => Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, Get(key), args);
}
