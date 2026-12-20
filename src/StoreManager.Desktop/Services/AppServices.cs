using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Services;

/// <summary>Onde ficam os dados deste computador.</summary>
public static class AppPaths
{
    public static string Folder { get; } = Environment.GetEnvironmentVariable("STOREMANAGER_DATA") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoreManager");

    public static string Database => Path.Combine(Folder, "loja.db");
    public static string Photos => Path.Combine(Folder, "fotos");
    public static string Prefs => Path.Combine(Folder, "preferencias.json");
}

/// <summary>Preferências deste computador (tema e último usuário).</summary>
public sealed class Prefs
{
    public bool Dark { get; set; }
    public string? LastUser { get; set; }

    public static Prefs Load()
    {
        try
        {
            if (File.Exists(AppPaths.Prefs)) return JsonSerializer.Deserialize<Prefs>(File.ReadAllText(AppPaths.Prefs)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.Folder);
        File.WriteAllText(AppPaths.Prefs, JsonSerializer.Serialize(this));
    }
}

/// <summary>Quem está usando o app agora.</summary>
public sealed class Session
{
    public User? User { get; set; }
    public bool IsAdmin => User?.IsAdmin == true;
}

/// <summary>Tema claro/escuro: troca as cores na hora e lembra a escolha.</summary>
public sealed partial class ThemeService(Prefs prefs) : ObservableObject
{
    public bool IsDark
    {
        get => prefs.Dark;
        set
        {
            if (prefs.Dark == value) return;
            prefs.Dark = value;
            prefs.Save();
            Apply();
            OnPropertyChanged();
            OnPropertyChanged(nameof(Icon));
            OnPropertyChanged(nameof(Hint));
        }
    }

    public SymbolRegular Icon => IsDark ? SymbolRegular.WeatherSunny24 : SymbolRegular.WeatherMoon24;
    public string Hint => IsDark ? "Deixar claro" : "Deixar escuro";

    [RelayCommand]
    public void Toggle() => IsDark = !IsDark;

    public void Apply()
    {
        var theme = IsDark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        ApplicationThemeManager.Apply(theme, WindowBackdropType.None, false);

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
