using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Usuários e perfis: Administrador, Gerente, Caixa, Atendente e Cozinha.</summary>
public sealed partial class UsersViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Usuários";

    public ObservableCollection<UserDto> Users { get; } = [];
    public IReadOnlyList<Option<UserRole>> Roles { get; } = Options.Of<UserRole>();

    [ObservableProperty] private UserDto? _selected;
    [ObservableProperty] private bool _editing;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _username = string.Empty;
    [ObservableProperty] private Option<UserRole>? _role;
    [ObservableProperty] private bool _active = true;
    [ObservableProperty] private string? _password;

    public string RolesHelp =>
        "Administrador: tudo. Gerente: tudo menos criar administradores. Caixa: PDV, caixa, recebimentos e painel. " +
        "Atendente: lança pedidos e clientes, não recebe. Cozinha: painel da cozinha.";

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Users.Clear();
        foreach (var u in await api.GetAsync<List<UserDto>>("/api/users")) Users.Add(u);
    });

    partial void OnSelectedChanged(UserDto? value)
    {
        if (value is not null) Fill(value);
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        Fill(null);
    }

    private void Fill(UserDto? u)
    {
        Editing = true;
        Name = u?.Name ?? string.Empty;
        Username = u?.Username ?? string.Empty;
        Role = Roles.First(r => r.Value == (u?.Role ?? UserRole.Atendente));
        Active = u?.Active ?? true;
        Password = null;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var request = new UserUpsertRequest(Name, Username, Role?.Value ?? UserRole.Atendente, Active, string.IsNullOrEmpty(Password) ? null : Password);
        if (Selected is { } u) await api.PutAsync<UserDto>($"/api/users/{u.Id}", request);
        else await api.PostAsync<UserDto>("/api/users", request);
        Password = null;
        await LoadAsync();
    }, "Usuário salvo.");
}
