namespace StoreManager.Api.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "StoreManager";
    public string Audience { get; set; } = "StoreManager.Desktop";
    /// <summary>Chave de assinatura (mínimo 32 caracteres). Configure por variável de ambiente Jwt__Key.</summary>
    public string Key { get; set; } = string.Empty;
    public int ExpirationHours { get; set; } = 14;
}

public static class Policies
{
    /// <summary>Administração e gerência: cadastros, financeiro, relatórios, usuários.</summary>
    public const string Management = "management";
    /// <summary>Quem opera o caixa: recebe pagamentos, abre e fecha caixa.</summary>
    public const string Cashier = "cashier";
}
