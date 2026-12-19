using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QRCoder;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Recebimento: forma de pagamento, valor, troco e QR Code Pix com o valor.</summary>
public sealed partial class PaymentViewModel : ObservableObject
{
    private readonly Func<decimal, Task<string?>> _pixPayload;

    public PaymentViewModel(decimal remaining, bool allowFiado, Func<decimal, Task<string?>> pixPayload)
    {
        Remaining = remaining;
        AllowFiado = allowFiado;
        _pixPayload = pixPayload;
        _amount = remaining;
        Methods = Options.Of<PaymentMethod>().Where(m => allowFiado || m.Value != PaymentMethod.Fiado).ToList();
        _selectedMethod = Methods[0];
    }

    public decimal Remaining { get; }
    public bool AllowFiado { get; }
    public IReadOnlyList<Option<PaymentMethod>> Methods { get; }

    [ObservableProperty] private Option<PaymentMethod> _selectedMethod;
    [ObservableProperty] private decimal _amount;
    [ObservableProperty] private decimal _change;
    [ObservableProperty] private BitmapImage? _pixQr;
    [ObservableProperty] private string? _pixCode;
    [ObservableProperty] private string? _error;

    partial void OnAmountChanged(decimal value) => UpdateChange();

    partial void OnSelectedMethodChanged(Option<PaymentMethod> value)
    {
        UpdateChange();
        if (value.Value != PaymentMethod.Dinheiro && Amount > Remaining) Amount = Remaining;
        _ = LoadPixAsync();
    }

    private void UpdateChange() =>
        Change = SelectedMethod.Value == PaymentMethod.Dinheiro && Amount > Remaining ? Amount - Remaining : 0;

    [RelayCommand]
    private void QuickAmount(string value)
    {
        if (decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v))
            Amount = v;
    }

    [RelayCommand]
    private void Exact() => Amount = Remaining;

    public async Task LoadPixAsync()
    {
        PixQr = null;
        PixCode = null;
        if (SelectedMethod.Value != PaymentMethod.Pix || Amount <= 0) return;
        var payload = await _pixPayload(Math.Min(Amount, Remaining));
        if (payload is null) return;
        PixCode = payload;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        PixQr = image;
    }

    public bool Validate()
    {
        Error = null;
        if (Amount <= 0) Error = "Informe o valor.";
        else if (SelectedMethod.Value != PaymentMethod.Dinheiro && Amount > Remaining) Error = "Só pagamento em dinheiro pode ser maior que o restante.";
        return Error is null;
    }
}
