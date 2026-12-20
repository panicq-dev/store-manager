using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Services;

/// <summary>Tema claro/escuro: troca as cores do app na hora e lembra a escolha neste computador.</summary>
public sealed partial class ThemeService : ObservableObject
{
    private static readonly Color AccentLight = Color.FromRgb(0x6B, 0x2D, 0x8B);
    private static readonly Color AccentDark = Color.FromRgb(0xA8, 0x6C, 0xD0);

    private readonly LocalSettingsStore _settings;

    public ThemeService(LocalSettingsStore settings)
    {
        _settings = settings;
        _isDark = settings.Current.DarkTheme;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText), nameof(ToggleIcon), nameof(ToggleHint))]
    private bool _isDark;

    /// <summary>Texto do botão: diz o que acontece ao clicar.</summary>
    public string ToggleText => IsDark ? "Modo claro" : "Modo escuro";
    public SymbolRegular ToggleIcon => IsDark ? SymbolRegular.WeatherSunny24 : SymbolRegular.WeatherMoon24;
    public string ToggleHint => IsDark ? "Clique para deixar o app claro" : "Clique para deixar o app escuro (melhor à noite)";

    partial void OnIsDarkChanged(bool value)
    {
        Apply();
        _settings.Current.DarkTheme = value;
        _settings.Save();
    }

    [RelayCommand]
    private void Toggle() => IsDark = !IsDark;

    public void Apply()
    {
        var theme = IsDark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        ApplicationThemeManager.Apply(theme, WindowBackdropType.None, false);
        ApplicationAccentColorManager.Apply(IsDark ? AccentDark : AccentLight, theme);

        // Troca a paleta própria do app (Themes/Palette.*.xaml).
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/StoreManager;component/Themes/Palette.{(IsDark ? "Dark" : "Light")}.xaml")
        };
        var old = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Palette.") == true);
        if (old is null) dictionaries.Add(palette);
        else dictionaries[dictionaries.IndexOf(old)] = palette;

        foreach (Window window in Application.Current.Windows)
            WindowBackgroundManager.UpdateBackground(window, theme, WindowBackdropType.None);
    }
}
