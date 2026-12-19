using StoreManager.Contracts;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.Services;

/// <summary>Usuário logado e permissões, usadas para montar o menu e liberar ações.</summary>
public sealed class SessionService
{
    public UserDto? User { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public StoreSettingsDto? Store { get; set; }
    /// <summary>Entrou sem servidor (login offline com credencial guardada neste computador).</summary>
    public bool OfflineLogin { get; private set; }

    public event Action? Changed;

    public bool IsLoggedIn => User is not null;
    public bool IsManager => User?.Role is UserRole.Admin or UserRole.Gerente;
    public bool IsCashier => User?.Role is UserRole.Admin or UserRole.Gerente or UserRole.Caixa;
    public bool IsAdmin => User?.Role is UserRole.Admin;

    public void Start(UserDto user, DateTimeOffset? expiresAt, bool offline = false)
    {
        User = user;
        ExpiresAt = expiresAt;
        OfflineLogin = offline;
        Changed?.Invoke();
    }

    public void End()
    {
        User = null;
        ExpiresAt = null;
        OfflineLogin = false;
        Changed?.Invoke();
    }
}
