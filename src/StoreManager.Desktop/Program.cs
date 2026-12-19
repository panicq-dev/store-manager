using Velopack;

namespace StoreManager.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Precisa rodar antes de tudo: trata instalação, atualização e desinstalação pelo Velopack.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
