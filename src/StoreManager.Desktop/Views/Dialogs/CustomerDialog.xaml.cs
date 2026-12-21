using System.Windows;
using StoreManager.Core.Data;
using StoreManager.Core.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Cadastrar ou editar um cliente.</summary>
public partial class CustomerDialog : DialogWindow
{
    private readonly StoreService _store;
    private readonly Customer? _customer;

    public Customer? Saved { get; private set; }

    public CustomerDialog(StoreService store, Customer? customer, string? name = null)
    {
        InitializeComponent();
        _store = store;
        _customer = customer;
        if (customer is not null)
        {
            TitleText.Text = "Editar cliente";
            NameBox.Text = customer.Name;
            PhoneBox.Text = customer.Phone ?? string.Empty;
            AddressBox.Text = customer.Address ?? string.Empty;
            NotesBox.Text = customer.Notes ?? string.Empty;
        }
        else NameBox.Text = name?.Trim() ?? string.Empty;
        Loaded += (_, _) =>
        {
            if (NameBox.Text.Length > 0) PhoneBox.Focus();
            else NameBox.Focus();
        };
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            Saved = _store.SaveCustomer(_customer?.Id, NameBox.Text, PhoneBox.Text, AddressBox.Text, NotesBox.Text);
            DialogResult = true;
        }
        catch (StoreException ex)
        {
            ErrorText.Text = ex.Message;
            ErrorBox.Visibility = Visibility.Visible;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
