using System.Globalization;
using System.Windows;
using System.Windows.Data;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true || (value is int i && i > 0);
        return flag ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Visible ^ Invert;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isNull = value is null || (value is string s && string.IsNullOrWhiteSpace(s));
        return isNull ^ Invert ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Variação percentual com seta: "▲ 12,5%" ou "▼ 3,0%".</summary>
public sealed class PercentChangeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        decimal d when d > 0 => $"▲ {d:N1}%",
        decimal d when d < 0 => $"▼ {Math.Abs(d):N1}%",
        decimal => "= 0%",
        _ => "sem base"
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Nomes amigáveis dos enums para a interface.</summary>
public sealed class EnumLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Labels.Of(value);
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public static class Labels
{
    public static string Of(object? value) => value switch
    {
        OrderType.Balcao => "Balcão",
        OrderType.Mesa => "Mesa",
        OrderType.Delivery => "Delivery",
        OrderType.Retirada => "Retirada",
        OrderStatus.Aberto => "Aberto",
        OrderStatus.EmPreparo => "Em preparo",
        OrderStatus.Pronto => "Pronto",
        OrderStatus.SaiuParaEntrega => "Saiu p/ entrega",
        OrderStatus.Finalizado => "Finalizado",
        OrderStatus.Cancelado => "Cancelado",
        OrderItemStatus.Pendente => "Pendente",
        OrderItemStatus.EmPreparo => "Em preparo",
        OrderItemStatus.Pronto => "Pronto",
        OrderItemStatus.Entregue => "Entregue",
        OrderItemStatus.Cancelado => "Cancelado",
        PaymentMethod.Dinheiro => "Dinheiro",
        PaymentMethod.Pix => "Pix",
        PaymentMethod.CartaoDebito => "Débito",
        PaymentMethod.CartaoCredito => "Crédito",
        PaymentMethod.ValeRefeicao => "Vale-refeição",
        PaymentMethod.Fiado => "Fiado",
        PaymentMethod.Outro => "Outro",
        MeasureUnit.Unidade => "un",
        MeasureUnit.Grama => "g",
        MeasureUnit.Quilograma => "kg",
        MeasureUnit.Mililitro => "ml",
        MeasureUnit.Litro => "L",
        MeasureUnit.Pacote => "pct",
        MeasureUnit.Caixa => "cx",
        StockMovementType.Entrada => "Entrada",
        StockMovementType.Venda => "Venda",
        StockMovementType.Ajuste => "Inventário",
        StockMovementType.Perda => "Perda",
        StockMovementType.Estorno => "Estorno",
        StockMovementType.Producao => "Produção",
        FinancialEntryType.Receita => "Receita",
        FinancialEntryType.Despesa => "Despesa",
        FinancialEntryStatus.Pendente => "Pendente",
        FinancialEntryStatus.Pago => "Pago",
        FinancialEntryStatus.Cancelado => "Cancelado",
        CashMovementType.Sangria => "Sangria",
        CashMovementType.Suprimento => "Suprimento",
        CashSessionStatus.Aberto => "Aberto",
        CashSessionStatus.Fechado => "Fechado",
        UserRole.Admin => "Administrador",
        UserRole.Gerente => "Gerente",
        UserRole.Caixa => "Caixa",
        UserRole.Atendente => "Atendente",
        UserRole.Cozinha => "Cozinha",
        PrintSector.Nenhum => "Não imprime",
        PrintSector.Cozinha => "Cozinha",
        PrintSector.Bar => "Bar",
        null => string.Empty,
        _ => value.ToString() ?? string.Empty
    };
}

/// <summary>Transforma um SymbolRegular em ícone (para a propriedade Icon dos botões do WPF-UI).</summary>
public sealed class SymbolToIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Wpf.Ui.Controls.SymbolRegular s ? new Wpf.Ui.Controls.SymbolIcon { Symbol = s } : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Cor em texto ("#RRGGBB") para pincel.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        try
        {
            if (value is string s && !string.IsNullOrWhiteSpace(s))
                return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(s));
        }
        catch (FormatException) { }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
