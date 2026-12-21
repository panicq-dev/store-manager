using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace StoreManager.Core.Services;

public enum LicenseState
{
    /// <summary>Licença boa e dentro do prazo.</summary>
    Valid,
    /// <summary>Nenhuma licença digitada ainda.</summary>
    Missing,
    /// <summary>Código com erro ou adulterado.</summary>
    Invalid,
    /// <summary>Código feito para outro computador.</summary>
    OtherMachine,
    /// <summary>Mensalidade vencida.</summary>
    Expired,
    /// <summary>Relógio do computador voltou no tempo (tentativa de burlar o vencimento).</summary>
    ClockBack
}

public sealed record LicenseInfo(LicenseState State, string? Customer = null, DateOnly? Expires = null, int DaysLeft = 0)
{
    public bool Ok => State == LicenseState.Valid;
    /// <summary>Vence em poucos dias: mostrar aviso.</summary>
    public bool EndingSoon => Ok && DaysLeft <= License.WarnDays;
}

/// <summary>
/// Licença por mensalidade. O dono gera, no computador dele, um código assinado com a chave privada
/// (que nunca vai para o repositório). O app só tem a chave pública: confere a assinatura, o computador
/// e a data de vencimento. Vencido, o sistema trava por completo até digitar um código novo.
/// Formato: SM1.&lt;dados&gt;.&lt;assinatura&gt;, dados = "cliente|código do computador|aaaammdd".
/// </summary>
public static class License
{
    public const int WarnDays = 5;
    private const string Prefix = "SM1.";

    /// <summary>Código curto do computador (ex.: "K7QM-2XPA-94HD") feito a partir do identificador do Windows.</summary>
    public static string MachineCode(string machineId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("storemanager:" + machineId.Trim().ToLowerInvariant()));
        var code = Base32(hash)[..12];
        return $"{code[..4]}-{code[4..8]}-{code[8..12]}";
    }

    /// <summary>Gera o código de licença (usado só pela ferramenta do dono, que tem a chave privada).</summary>
    public static string Create(ECDsa privateKey, string customer, string machineCode, DateOnly expires)
    {
        customer = customer.Replace("|", " ").Trim();
        var data = Encoding.UTF8.GetBytes($"{customer}|{NormalizeCode(machineCode)}|{expires:yyyyMMdd}");
        var signature = privateKey.SignData(data, HashAlgorithmName.SHA256);
        return Prefix + B64(data) + "." + B64(signature);
    }

    /// <summary>
    /// Confere a licença. <paramref name="lastSeen"/> é o maior horário em que o app já rodou:
    /// se o relógio de agora estiver bem antes dele, alguém voltou o relógio.
    /// </summary>
    public static LicenseInfo Check(string? key, string publicKeyPem, string machineCode, DateTime now, DateTime? lastSeen = null)
    {
        if (string.IsNullOrWhiteSpace(key)) return new(LicenseState.Missing);
        key = string.Concat(key.Where(c => !char.IsWhiteSpace(c)));
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) return new(LicenseState.Invalid);
        var parts = key[Prefix.Length..].Split('.');
        if (parts.Length != 2) return new(LicenseState.Invalid);

        byte[] data, signature;
        try
        {
            data = UnB64(parts[0]);
            signature = UnB64(parts[1]);
        }
        catch (FormatException) { return new(LicenseState.Invalid); }

        using var ecdsa = ECDsa.Create();
        try { ecdsa.ImportFromPem(publicKeyPem); }
        catch (ArgumentException) { return new(LicenseState.Invalid); }
        if (!ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256)) return new(LicenseState.Invalid);

        var fields = Encoding.UTF8.GetString(data).Split('|');
        if (fields.Length != 3 ||
            !DateOnly.TryParseExact(fields[2], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expires))
            return new(LicenseState.Invalid);

        var customer = fields[0];
        if (fields[1] != NormalizeCode(machineCode)) return new(LicenseState.OtherMachine, customer, expires);
        // Uma hora de folga para horário de verão e acertos do relógio.
        if (lastSeen is { } seen && now < seen.AddHours(-1)) return new(LicenseState.ClockBack, customer, expires);

        var today = DateOnly.FromDateTime(now);
        if (today > expires) return new(LicenseState.Expired, customer, expires);
        return new(LicenseState.Valid, customer, expires, expires.DayNumber - today.DayNumber);
    }

    /// <summary>Texto para a tela de ativação.</summary>
    public static string Explain(LicenseInfo info) => info.State switch
    {
        LicenseState.Valid => info.DaysLeft == 0 ? "A mensalidade vence hoje." : $"Licença ativa até {info.Expires:dd/MM/yyyy}.",
        LicenseState.Missing => "Este computador ainda não foi ativado.",
        LicenseState.Invalid => "O código de ativação está errado. Confira se copiou ele inteiro.",
        LicenseState.OtherMachine => "Este código é de outro computador. Peça um código para o código deste computador.",
        LicenseState.Expired => $"A mensalidade venceu em {info.Expires:dd/MM/yyyy}. O sistema fica travado até ativar de novo.",
        LicenseState.ClockBack => "A data do computador está atrasada. Acerte a data e a hora do Windows e abra de novo.",
        _ => string.Empty
    };

    private static string NormalizeCode(string code) => string.Concat(code.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] UnB64(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private static string Base32(byte[] bytes)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // sem I, O, 0, 1 para não confundir
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        return sb.ToString();
    }
}
