using System.Globalization;
using System.Text;

namespace StoreManager.Core.Services;

/// <summary>PDF mínimo de uma página com uma imagem JPEG (o papel da cozinha quando não há impressora).</summary>
public static class SimplePdf
{
    /// <param name="pageWidth">Largura da página em pontos (1/72 pol.).</param>
    public static byte[] FromJpeg(byte[] jpeg, int pixelWidth, int pixelHeight, double pageWidth, double pageHeight)
    {
        var w = pageWidth.ToString("0.##", CultureInfo.InvariantCulture);
        var h = pageHeight.ToString("0.##", CultureInfo.InvariantCulture);
        using var pdf = new MemoryStream();
        var offsets = new List<long>();
        void Write(string text) { var b = Encoding.ASCII.GetBytes(text); pdf.Write(b, 0, b.Length); }
        void Obj(string body) { offsets.Add(pdf.Position); Write($"{offsets.Count} 0 obj\n{body}\nendobj\n"); }

        Write("%PDF-1.4\n%\u00e2\u00e3\n");
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        Obj("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Obj($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>");
        offsets.Add(pdf.Position);
        Write($"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {pixelWidth} /Height {pixelHeight} /ColorSpace /DeviceRGB " +
              $"/BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
        pdf.Write(jpeg, 0, jpeg.Length);
        Write("\nendstream\nendobj\n");
        var content = $"q {w} 0 0 {h} 0 0 cm /Im0 Do Q";
        Obj($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");

        var xref = pdf.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Write($"{o:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return pdf.ToArray();
    }
}
