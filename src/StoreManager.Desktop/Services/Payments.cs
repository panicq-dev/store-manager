using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using StoreManager.Core.Services;
using StoreManager.Core.Services.Payments;

namespace StoreManager.Desktop.Services;

/// <summary>Cifra as chaves de acesso com o usuário do Windows (só este PC e este usuário abrem).</summary>
public static class Secrets
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = "StoreManager.Pagamentos"u8.ToArray();

    public static string Protect(string plain) =>
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix)) return stored;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return string.Empty; // cifrado em outro PC/usuário: precisa colocar a chave de novo
        }
    }
}

/// <summary>Ponto único para ler as configurações de pagamento e criar os clientes das APIs.</summary>
public sealed class PaymentGateway(StoreService store)
{
    public static HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(25) };

    public PaymentSettings Load() => PaymentSettings.Load(store, Secrets.Unprotect);

    public void Save(PaymentSettings settings) => settings.Save(store, Secrets.Protect);

    public IPixProvider? Pix() => Load().PixProvider(Http, store.StoreName);

    public ICardTerminalProvider? Card() => Load().CardProvider(Http);
}
