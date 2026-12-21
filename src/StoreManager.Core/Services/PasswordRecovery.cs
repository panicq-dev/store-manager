using System.Security.Cryptography;
using System.Text.Json;

namespace StoreManager.Core.Services;

/// <summary>
/// "Esqueci minha senha" sem internet: o código vai para um arquivo na pasta de dados do app.
/// Só quem consegue abrir a pasta do Windows deste computador consegue ler o código.
/// </summary>
public static class PasswordRecovery
{
    public const string FileName = "codigo-para-trocar-senha.txt";
    private static readonly TimeSpan Validity = TimeSpan.FromMinutes(15);

    private sealed record Ticket(string Username, string Code, DateTime ExpiresAt, int Tries = 0);
    private const int MaxTries = 5;

    private static string Hidden(string folder) => Path.Combine(folder, ".recuperacao.json");

    /// <summary>Gera o código, grava o arquivo para a pessoa ler (em <paramref name="noteFolder"/>, ex.: Área de Trabalho) e retorna o caminho dele.</summary>
    public static string Create(StoreService store, string folder, string username, string? noteFolder = null)
    {
        username = username.Trim().ToLower();
        if (!store.GetUsers().Any(u => u.Username == username && u.Active))
            throw new StoreException("Não achei esse usuário. Confira como ele foi escrito.");
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var ticket = new Ticket(username, code, DateTime.Now.Add(Validity));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Hidden(folder), JsonSerializer.Serialize(ticket));
        var file = Path.Combine(noteFolder ?? folder, FileName);
        File.WriteAllText(file,
            $"Código para trocar a senha do usuário \"{username}\": {code}\r\n\r\n" +
            $"Vale até {ticket.ExpiresAt:HH:mm}. Depois de usar, este arquivo é apagado sozinho.\r\n");
        return file;
    }

    /// <summary>Confere o código e troca a senha. Apaga o código depois de usado.</summary>
    public static void Reset(StoreService store, string folder, string username, string code, string newPassword, string? noteFolder = null)
    {
        username = username.Trim().ToLower();
        Ticket? ticket = null;
        try
        {
            if (File.Exists(Hidden(folder))) ticket = JsonSerializer.Deserialize<Ticket>(File.ReadAllText(Hidden(folder)));
        }
        catch (JsonException) { }
        if (ticket is null || ticket.Username != username)
            throw new StoreException("Gere o código primeiro, no botão \"Gerar código\".");
        if (ticket.ExpiresAt < DateTime.Now)
            throw new StoreException("O código venceu. Gere outro.");
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(ticket.Code), System.Text.Encoding.UTF8.GetBytes(code.Trim())))
        {
            var tries = ticket.Tries + 1;
            if (tries >= MaxTries)
            {
                File.Delete(Hidden(folder));
                File.Delete(Path.Combine(noteFolder ?? folder, FileName));
                throw new StoreException("Código errado muitas vezes. Gere um código novo.");
            }
            File.WriteAllText(Hidden(folder), JsonSerializer.Serialize(ticket with { Tries = tries }));
            throw new StoreException($"Código errado. Confira no arquivo que abriu ({MaxTries - tries} tentativa(s) restante(s)).");
        }
        store.ResetPassword(username, newPassword);
        File.Delete(Hidden(folder));
        File.Delete(Path.Combine(noteFolder ?? folder, FileName));
    }
}
