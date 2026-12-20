using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using StoreManager.Core.Data;

namespace StoreManager.Desktop.Converters;

/// <summary>true/número maior que zero/texto preenchido → visível. Invert troca.</summary>
public sealed class VisibleIf : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var on = value switch
        {
            bool b => b,
            int i => i > 0,
            decimal d => d != 0,
            string s => !string.IsNullOrWhiteSpace(s),
            null => false,
            _ => true
        };
        return on ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Caminho da foto → imagem (sem travar o arquivo e já reduzida).</summary>
public sealed class PhotoConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path)) return null;
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            img.DecodePixelWidth = parameter is string w && int.TryParse(w, out var width) ? width : 480;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Nomes em português para mostrar na tela.</summary>
public sealed class LabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Labels.Of(value);
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public static class Labels
{
    public static string Of(object? value) => value switch
    {
        OrderType.Balcao => "Balcão",
        OrderType.Mesa => "Mesa",
        OrderType.Delivery => "Delivery",
        OrderType.Retirada => "Retirada",
        PaymentMethod.Dinheiro => "Dinheiro",
        PaymentMethod.Cartao => "Cartão",
        PaymentMethod.Pix => "Pix",
        SaleStatus.Aberta => "Em aberto",
        SaleStatus.Paga => "Paga",
        SaleStatus.Cancelada => "Cancelada",
        null => string.Empty,
        _ => value.ToString() ?? string.Empty
    };
}

/// <summary>Variação em %: "▲ 12,5%", "▼ 3%" ou "sem comparação".</summary>
public sealed class ChangeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        decimal d when d > 0 => $"▲ {d:0.#}%",
        decimal d when d < 0 => $"▼ {Math.Abs(d):0.#}%",
        decimal => "= igual",
        _ => "sem comparação"
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Liga RadioButton a um enum: IsChecked="{Binding Tipo, Converter={StaticResource EnumIs}, ConverterParameter=Mesa}".</summary>
public sealed class EnumIsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && parameter is string p && value.ToString() == p;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string p ? Enum.Parse(targetType, p) : Binding.DoNothing;
}
