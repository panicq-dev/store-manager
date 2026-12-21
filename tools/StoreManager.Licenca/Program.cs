using System.Globalization;
using System.Security.Cryptography;
using StoreManager.Core.Services;

// Ferramenta do dono do sistema.
//   licenca chaves                      cria o par de chaves (uma vez só)
//   licenca gerar                       pergunta cliente, código do computador e vencimento
//   licenca gerar "Cliente" XXXX-XXXX-XXXX 2027-01-31   (ou +1 para 1 mês a partir de hoje)
// A chave privada fica FORA do repositório, na pasta abaixo (ou em STOREMANAGER_LICENCA).

var folder = Environment.GetEnvironmentVariable("STOREMANAGER_LICENCA") is { Length: > 0 } custom
    ? custom
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StoreManagerLicenca");
var privatePath = Path.Combine(folder, "chave-privada.pem");
var publicPath = Path.Combine(folder, "chave-publica.pem");

switch (args.FirstOrDefault()?.ToLowerInvariant())
{
    case "chaves":
        if (File.Exists(privatePath))
        {
            Console.WriteLine($"Já existe uma chave em {privatePath}. Não vou trocar (os códigos antigos parariam de funcionar).");
            Console.WriteLine();
            Console.WriteLine(File.ReadAllText(publicPath));
            return 1;
        }
        Directory.CreateDirectory(folder);
        using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            File.WriteAllText(privatePath, key.ExportPkcs8PrivateKeyPem());
            File.WriteAllText(publicPath, key.ExportSubjectPublicKeyInfoPem());
        }
        Console.WriteLine($"Chave privada criada em: {privatePath}");
        Console.WriteLine("GUARDE UMA CÓPIA dela num lugar seguro (pendrive, cofre de senhas). Sem ela não dá para gerar códigos novos.");
        Console.WriteLine("NUNCA coloque a chave privada no GitHub.");
        Console.WriteLine();
        Console.WriteLine("Chave pública (esta pode ir para o app):");
        Console.WriteLine(File.ReadAllText(publicPath));
        return 0;

    case "gerar":
        if (!File.Exists(privatePath))
        {
            Console.WriteLine("Ainda não tem chave. Rode primeiro: licenca chaves");
            return 1;
        }
        var customer = args.Length > 1 ? args[1] : Ask("Nome do cliente (loja)");
        var machine = args.Length > 2 ? args[2] : Ask("Código do computador (aparece na tela de ativação)");
        var until = args.Length > 3 ? args[3] : Ask("Vence quando? (ex.: 2027-01-31, ou +1 para 1 mês, +3 para 3 meses)");
        var expires = ParseDate(until);
        if (expires is null)
        {
            Console.WriteLine("Data inválida. Use 2027-01-31 ou +1.");
            return 1;
        }
        using (var key = ECDsa.Create())
        {
            key.ImportFromPem(File.ReadAllText(privatePath));
            var code = License.Create(key, customer, machine, expires.Value);
            Console.WriteLine();
            Console.WriteLine($"Código para {customer} ({machine.ToUpperInvariant()}), válido até {expires:dd/MM/yyyy}:");
            Console.WriteLine();
            Console.WriteLine(code);
            Console.WriteLine();
        }
        return 0;

    default:
        Console.WriteLine("Uso:");
        Console.WriteLine("  licenca chaves     cria as chaves (uma vez só)");
        Console.WriteLine("  licenca gerar      gera o código de um cliente");
        return 0;
}

static string Ask(string question)
{
    Console.Write(question + ": ");
    return Console.ReadLine()?.Trim() ?? string.Empty;
}

static DateOnly? ParseDate(string text)
{
    text = text.Trim();
    var today = DateOnly.FromDateTime(DateTime.Today);
    if (text.StartsWith('+') && int.TryParse(text[1..], out var months) && months > 0) return today.AddMonths(months);
    string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy"];
    return DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
