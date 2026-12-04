using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.App.Services;

public sealed class LocalizationManager : INotifyPropertyChanged
{
    public static LocalizationManager Instance { get; } = new();

    private static readonly CultureInfo InitialSystemCulture = CultureInfo.CurrentCulture;
    private static readonly CultureInfo InitialSystemUiCulture = CultureInfo.CurrentUICulture;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? CultureChanged;

    public CultureInfo CurrentUiCulture { get; private set; } = CultureInfo.CurrentUICulture;

    public string this[string key] => Strings.Get(key, CurrentUiCulture);

    public string Get(string key) => Strings.Get(key, CurrentUiCulture);

    public string Format(string key, params object?[] args)
        => string.Format(CurrentUiCulture, Get(key), args);

    public void ApplyLanguage(string? languageCode)
    {
        CultureInfo uiCulture;
        CultureInfo formatCulture;

        if (string.IsNullOrWhiteSpace(languageCode))
        {
            uiCulture = InitialSystemUiCulture;
            formatCulture = InitialSystemCulture;
        }
        else
        {
            uiCulture = CultureInfo.GetCultureInfo(languageCode);
            formatCulture = languageCode switch
            {
                "de" => CultureInfo.GetCultureInfo("de-DE"),
                "fr" => CultureInfo.GetCultureInfo("fr-FR"),
                "es" => CultureInfo.GetCultureInfo("es-ES"),
                "ja" => CultureInfo.GetCultureInfo("ja-JP"),
                "en" => CultureInfo.GetCultureInfo("en-US"),
                _ => uiCulture
            };
        }

        CurrentUiCulture = uiCulture;
        CultureInfo.CurrentUICulture = uiCulture;
        CultureInfo.CurrentCulture = formatCulture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = formatCulture;

        // Notify all WPF index bindings: {Binding [Key], Source={x:Static ...}}
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        CultureChanged?.Invoke();

        if (Application.Current is not null)
        {
            var lang = XmlLanguage.GetLanguage(formatCulture.IetfLanguageTag);
            foreach (Window w in Application.Current.Windows)
            {
                w.Language = lang;
            }
        }
    }
}
