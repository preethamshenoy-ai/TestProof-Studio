using System.Globalization;
using System.Resources;

namespace TestProofStudio.Core.Resources;

public static class Strings
{
    public static ResourceManager ResourceManager { get; } =
        new("TestProofStudio.Core.Resources.Strings", typeof(Strings).Assembly);

    public static string Get(string key, CultureInfo? culture = null)
    {
        var target = culture ?? CultureInfo.CurrentUICulture;
        return ResourceManager.GetString(key, target)
            ?? ResourceManager.GetString(key, CultureInfo.InvariantCulture)
            ?? key;
    }

    public static string Format(string key, params object?[] args)
        => string.Format(CultureInfo.CurrentUICulture, Get(key), args);

    public static string Format(CultureInfo culture, string key, params object?[] args)
        => string.Format(culture, Get(key, culture), args);
}
