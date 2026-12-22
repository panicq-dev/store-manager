namespace StoreManager.Desktop.Services;

/// <summary>Nome do produto (aparece nas janelas). Pastas e o .exe continuam "StoreManager" para não perder dados.</summary>
public static class AppInfo
{
    public const string Name = "Vendaí";

    /// <summary>Endereço do servidor do robô na Vercel (https://...). Preenchido, a instalação não pergunta o endereço.</summary>
    public const string WhatsAppServer = "https://whatsapp-vendai.vercel.app";
}
