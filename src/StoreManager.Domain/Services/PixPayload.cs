using System.Globalization;
using System.Text;

namespace StoreManager.Domain.Services;

/// <summary>Gera o "Pix copia e cola" (BR Code estático, padrão EMV do Banco Central).
/// O texto gerado pode ser mostrado como QR Code na tela ou impresso no cupom.</summary>
public static class PixPayload
{
    public static string Build(string pixKey, string merchantName, string merchantCity,
        decimal? amount = null, string? txId = null, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(pixKey))
            throw new ArgumentException("Chave Pix não configurada.", nameof(pixKey));

        var account = Field("00", "br.gov.bcb.pix") + Field("01", pixKey.Trim());
        if (!string.IsNullOrWhiteSpace(description))
            account += Field("02", Limit(Sanitize(description), 40));

        var sb = new StringBuilder();
        sb.Append(Field("00", "01"));
        sb.Append(Field("26", account));
        sb.Append(Field("52", "0000"));
        sb.Append(Field("53", "986"));
        if (amount is > 0)
            sb.Append(Field("54", amount.Value.ToString("0.00", CultureInfo.InvariantCulture)));
        sb.Append(Field("58", "BR"));
        sb.Append(Field("59", Limit(Sanitize(merchantName), 25)));
        sb.Append(Field("60", Limit(Sanitize(merchantCity), 15)));

        var tx = string.IsNullOrWhiteSpace(txId) ? "***" : Limit(new string(txId.Where(char.IsAsciiLetterOrDigit).ToArray()), 25);
        if (tx.Length == 0) tx = "***";
        sb.Append(Field("62", Field("05", tx)));

        sb.Append("6304");
        sb.Append(Crc16(sb.ToString()).ToString("X4"));
        return sb.ToString();
    }

    private static string Field(string id, string value) => id + value.Length.ToString("00") + value;

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>Remove acentos e caracteres fora do ASCII, exigência do padrão.</summary>
    public static string Sanitize(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is >= ' ' and <= '~') sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>CRC16-CCITT (polinômio 0x1021, valor inicial 0xFFFF).</summary>
    public static ushort Crc16(string data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(data))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }
}
