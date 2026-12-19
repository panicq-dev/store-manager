using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace StoreManager.Desktop;

public static class ThemeHelper
{
    /// <summary>Cor de destaque roxo-açaí.</summary>
    public static readonly Color Accent = Color.FromRgb(0x6B, 0x2D, 0x8B);

    public static void Apply(bool dark)
    {
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light);
        ApplicationAccentColorManager.Apply(Accent, dark ? ApplicationTheme.Dark : ApplicationTheme.Light);
    }
}
