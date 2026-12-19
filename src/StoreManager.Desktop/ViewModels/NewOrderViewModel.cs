using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Abertura de pedido/comanda: tipo, mesa ou ficha, cliente e entrega.</summary>
public sealed partial class NewOrderViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public NewOrderViewModel(ApiClient api, OrderType type, decimal defaultDeliveryFee)
    {
        _api = api;
        _selectedType = Types.First(t => t.Value == type);
        _deliveryFee = type == OrderType.Delivery ? defaultDeliveryFee : 0;
        DefaultDeliveryFee = defaultDeliveryFee;
    }

    public IReadOnlyList<Option<OrderType>> Types { get; } = Options.Of<OrderType>();
    public decimal DefaultDeliveryFee { get; }
    public ObservableCollection<CustomerDto> Results { get; } = [];

    [ObservableProperty] private Option<OrderType> _selectedType;
    [ObservableProperty] private string? _identifier;
    [ObservableProperty] private string? _search;
    [ObservableProperty] private CustomerDto? _selectedCustomer;
    [ObservableProperty] private string? _customerName;
    [ObservableProperty] private string? _customerPhone;
    [ObservableProperty] private string? _deliveryAddress;
    [ObservableProperty] private decimal _deliveryFee;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _error;

    public bool IsDelivery => SelectedType.Value == OrderType.Delivery;
    public string IdentifierLabel => SelectedType.Value == OrderType.Mesa ? "Número da mesa" : "Comanda / ficha / nome no balcão";

    partial void OnSelectedTypeChanged(Option<OrderType> value)
    {
        OnPropertyChanged(nameof(IsDelivery));
        OnPropertyChanged(nameof(IdentifierLabel));
        DeliveryFee = value.Value == OrderType.Delivery ? DefaultDeliveryFee : 0;
    }

    partial void OnSelectedCustomerChanged(CustomerDto? value)
    {
        if (value is null) return;
        CustomerName = value.Name;
        CustomerPhone = value.Phone;
        DeliveryAddress = string.Join(" - ", new[] { value.Address, value.Neighborhood, value.AddressReference }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    [RelayCommand]
    private async Task SearchCustomersAsync()
    {
        Results.Clear();
        if (string.IsNullOrWhiteSpace(Search)) return;
        try
        {
            foreach (var c in await _api.GetAsync<List<CustomerDto>>($"/api/customers?search={Uri.EscapeDataString(Search)}"))
                Results.Add(c);
            if (Results.Count == 0) Error = "Nenhum cliente encontrado. Preencha nome e telefone para cadastrar.";
            else Error = null;
        }
        catch (Exception ex) when (ex is ApiException or OfflineException)
        {
            Error = ex.Message;
        }
    }

    /// <summary>Monta o pedido. No delivery sem cliente cadastrado, cadastra com nome e telefone.</summary>
    public async Task<OrderCreateRequest?> BuildAsync()
    {
        Error = null;
        if (SelectedType.Value == OrderType.Mesa && string.IsNullOrWhiteSpace(Identifier))
        {
            Error = "Informe o número da mesa.";
            return null;
        }
        if (IsDelivery && string.IsNullOrWhiteSpace(DeliveryAddress))
        {
            Error = "Informe o endereço de entrega.";
            return null;
        }

        var customerId = SelectedCustomer?.Id;
        if (customerId is null && IsDelivery && !string.IsNullOrWhiteSpace(CustomerName) && !string.IsNullOrWhiteSpace(CustomerPhone))
        {
            var created = await _api.PostAsync<CustomerDto>("/api/customers",
                new CustomerUpsertRequest(CustomerName!, CustomerPhone, null, DeliveryAddress, null, null, null, null));
            customerId = created.Id;
        }

        return new OrderCreateRequest(SelectedType.Value, Identifier, customerId, CustomerName, CustomerPhone,
            IsDelivery ? DeliveryAddress : null, Notes, DeliveryFee, null, Guid.CreateVersion7());
    }
}
