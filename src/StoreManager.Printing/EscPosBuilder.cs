using System.Text;

namespace StoreManager.Printing;

public enum Align : byte { Left = 0, Center = 1, Right = 2 }

/// <summary>Code pages suportadas pela maioria das térmicas (Epson, Elgin, Bematech, Daruma, Knup).</summary>
public enum PrinterCodePage
{
    /// <summary>PC850 Multilíngue (ESC t 2): o mais compatível.</summary>
    Cp850 = 850,
    /// <summary>PC860 Português (ESC t 3).</summary>
    Cp860 = 860
}

/// <summary>Monta comandos ESC/POS para impressoras térmicas de cupom (58 mm ou 80 mm).</summary>
public sealed class EscPosBuilder
{
    private const byte Esc = 0x1B, Gs = 0x1D, Lf = 0x0A;
    private readonly MemoryStream _buffer = new();
    private readonly Encoding _encoding;

    static EscPosBuilder() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public EscPosBuilder(int columns = 48, PrinterCodePage codePage = PrinterCodePage.Cp850)
    {
        Columns = columns;
        _encoding = Encoding.GetEncoding((int)codePage);
        Raw(Esc, (byte)'@'); // inicializa
        Raw(Esc, (byte)'t', codePage == PrinterCodePage.Cp860 ? (byte)3 : (byte)2);
    }

    public int Columns { get; }

    public EscPosBuilder Raw(params byte[] bytes)
    {
        _buffer.Write(bytes);
        return this;
    }

    public EscPosBuilder Align(Align align) => Raw(Esc, (byte)'a', (byte)align);
    public EscPosBuilder Bold(bool on = true) => Raw(Esc, (byte)'E', on ? (byte)1 : (byte)0);

    /// <summary>Tamanho do texto: 1 = normal, 2 = dobro (largura e altura).</summary>
    public EscPosBuilder Size(int width = 1, int height = 1)
    {
        var w = (byte)(Math.Clamp(width, 1, 8) - 1);
        var h = (byte)(Math.Clamp(height, 1, 8) - 1);
        return Raw(Gs, (byte)'!', (byte)((w << 4) | h));
    }

    public EscPosBuilder Text(string text)
    {
        _buffer.Write(_encoding.GetBytes(text));
        return this;
    }

    public EscPosBuilder Line(string text = "") => Text(text).Raw(Lf);

    /// <summary>Quebra o texto em várias linhas respeitando a largura do papel.</summary>
    public EscPosBuilder Wrapped(string text, int? columns = null)
    {
        foreach (var line in TextLayout.Wrap(text, columns ?? Columns))
            Line(line);
        return this;
    }

    public EscPosBuilder Separator(char c = '-') => Line(new string(c, Columns));

    /// <summary>Texto à esquerda e valor à direita na mesma linha.</summary>
    public EscPosBuilder Pair(string left, string right, int? columns = null) =>
        Line(TextLayout.Pair(left, right, columns ?? Columns));

    public EscPosBuilder Feed(int lines = 1) => Raw(Esc, (byte)'d', (byte)Math.Clamp(lines, 0, 255));

    /// <summary>Corte parcial do papel, com avanço para não cortar o texto.</summary>
    public EscPosBuilder Cut() => Feed(4).Raw(Gs, (byte)'V', 66, 0);

    /// <summary>Pulso para abrir a gaveta de dinheiro conectada à impressora.</summary>
    public EscPosBuilder OpenDrawer() => Raw(Esc, (byte)'p', 0, 25, 250);

    /// <summary>QR Code nativo da impressora (modelo 2). Usado para o Pix.</summary>
    public EscPosBuilder QrCode(string data, int moduleSize = 6)
    {
        var bytes = Encoding.ASCII.GetBytes(data);
        var len = bytes.Length + 3;
        var pL = (byte)(len % 256);
        var pH = (byte)(len / 256);
        Raw(Gs, (byte)'(', (byte)'k', 4, 0, 49, 65, 50, 0);                       // modelo 2
        Raw(Gs, (byte)'(', (byte)'k', 3, 0, 49, 67, (byte)Math.Clamp(moduleSize, 1, 16)); // tamanho
        Raw(Gs, (byte)'(', (byte)'k', 3, 0, 49, 69, 49);                          // correção M
        Raw(Gs, (byte)'(', (byte)'k', pL, pH, 49, 80, 48);                        // armazena
        Raw(bytes);
        Raw(Gs, (byte)'(', (byte)'k', 3, 0, 49, 81, 48);                          // imprime
        return this;
    }

    public byte[] ToArray() => _buffer.ToArray();
}

public static class TextLayout
{
    public static string Pair(string left, string right, int columns)
    {
        var space = columns - right.Length - 1;
        if (space < 1) return Truncate(left + " " + right, columns);
        var l = left.Length > space ? left[..space] : left;
        return l + new string(' ', columns - l.Length - right.Length) + right;
    }

    public static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    public static IEnumerable<string> Wrap(string text, int columns)
    {
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var w = word;
                while (w.Length > columns)
                {
                    if (line.Length > 0) { yield return line.ToString(); line.Clear(); }
                    yield return w[..columns];
                    w = w[columns..];
                }
                if (line.Length + w.Length + (line.Length > 0 ? 1 : 0) > columns)
                {
                    yield return line.ToString();
                    line.Clear();
                }
                if (line.Length > 0) line.Append(' ');
                line.Append(w);
            }
            yield return line.ToString();
        }
    }
}
