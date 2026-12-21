namespace StoreManager.Core.Services.Payments;

public enum PixProviderKind { Nenhum, MercadoPago, PagBank }

public enum CardProviderKind { Manual, MercadoPago }

/// <summary>
/// O que foi configurado em Configurações (engrenagem) > Maquininha e Pix. As chaves de acesso passam por
/// <c>protect</c>/<c>unprotect</c> (no Windows, ficam cifradas para o usuário do PC).
/// </summary>
public sealed class PaymentSettings
{
    public PixProviderKind Pix { get; set; }
    public CardProviderKind Card { get; set; }
    public string MercadoPagoToken { get; set; } = string.Empty;
    public string MercadoPagoEmail { get; set; } = string.Empty;
    public string MercadoPagoTerminal { get; set; } = string.Empty;
    public string PagBankToken { get; set; } = string.Empty;
    public bool PagBankSandbox { get; set; }
    public string PagBankEmail { get; set; } = string.Empty;
    public string PagBankTaxId { get; set; } = string.Empty;

    public static PaymentSettings Load(StoreService store, Func<string, string> unprotect)
    {
        string Secret(string key) => store.GetSetting(key) is { Length: > 0 } v ? unprotect(v) : string.Empty;
        return new PaymentSettings
        {
            Pix = Enum.TryParse<PixProviderKind>(store.GetSetting("pay.pix"), out var pix) ? pix : PixProviderKind.Nenhum,
            Card = Enum.TryParse<CardProviderKind>(store.GetSetting("pay.card"), out var card) ? card : CardProviderKind.Manual,
            MercadoPagoToken = Secret("mp.token"),
            MercadoPagoEmail = store.GetSetting("mp.email"),
            MercadoPagoTerminal = store.GetSetting("mp.terminal"),
            PagBankToken = Secret("pb.token"),
            PagBankSandbox = store.GetSetting("pb.sandbox") == "1",
            PagBankEmail = store.GetSetting("pb.email"),
            PagBankTaxId = store.GetSetting("pb.taxid"),
        };
    }

    public void Save(StoreService store, Func<string, string> protect)
    {
        store.SetSetting("pay.pix", Pix.ToString());
        store.SetSetting("pay.card", Card.ToString());
        store.SetSetting("mp.token", MercadoPagoToken.Trim().Length == 0 ? string.Empty : protect(MercadoPagoToken.Trim()));
        store.SetSetting("mp.email", MercadoPagoEmail.Trim());
        store.SetSetting("mp.terminal", MercadoPagoTerminal.Trim());
        store.SetSetting("pb.token", PagBankToken.Trim().Length == 0 ? string.Empty : protect(PagBankToken.Trim()));
        store.SetSetting("pb.sandbox", PagBankSandbox ? "1" : "0");
        store.SetSetting("pb.email", PagBankEmail.Trim());
        store.SetSetting("pb.taxid", PagBankTaxId.Trim());
    }

    public MercadoPagoClient MercadoPago(HttpClient http) => new(http, MercadoPagoToken, MercadoPagoEmail, MercadoPagoTerminal);

    public IPixProvider? PixProvider(HttpClient http, string storeName) => Pix switch
    {
        PixProviderKind.MercadoPago => MercadoPago(http),
        PixProviderKind.PagBank => new PagBankClient(http, PagBankToken, PagBankSandbox, storeName, PagBankEmail, PagBankTaxId),
        _ => null
    };

    public ICardTerminalProvider? CardProvider(HttpClient http) =>
        Card == CardProviderKind.MercadoPago ? MercadoPago(http) : null;
}
