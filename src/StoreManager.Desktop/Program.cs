namespace StoreManager.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // O instalador procura este nome para pedir que o Vendaí seja fechado antes de atualizar ou remover.
        using var open = new Mutex(false, "VendaiAberto");

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
