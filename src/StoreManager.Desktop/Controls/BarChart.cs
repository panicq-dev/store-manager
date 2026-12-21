using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StoreManager.Desktop.Controls;

/// <summary>Dados do gráfico: uma série principal (A) e, opcional, uma para comparar (B).</summary>
public sealed record ChartData(IReadOnlyList<string> Labels, IReadOnlyList<double> A, IReadOnlyList<double>? B, string AName, string BName,
    IReadOnlyList<string>? Tips = null)
{
    public bool IsEmpty => A.All(v => v == 0) && (B is null || B.All(v => v == 0));
}

/// <summary>
/// Gráfico de barras agrupadas, desenhado na mão (sem biblioteca): barras lado a lado,
/// linhas de grade com valores em reais e um balão com os números ao passar o mouse.
/// </summary>
public sealed class BarChart : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(ChartData), typeof(BarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((BarChart)d).Grow()));
    /// <summary>Quanto das barras já subiu (0 a 1).</summary>
    private static readonly DependencyProperty GrownProperty = Register("Grown", typeof(double), 1d);
    public static readonly DependencyProperty ABrushProperty = Register(nameof(ABrush), typeof(Brush), Brushes.SlateBlue);
    public static readonly DependencyProperty BBrushProperty = Register(nameof(BBrush), typeof(Brush), Brushes.LightGray);
    public static readonly DependencyProperty TextBrushProperty = Register(nameof(TextBrush), typeof(Brush), Brushes.Gray);
    public static readonly DependencyProperty GridBrushProperty = Register(nameof(GridBrush), typeof(Brush), Brushes.LightGray);
    public static readonly DependencyProperty TipBrushProperty = Register(nameof(TipBrush), typeof(Brush), Brushes.White);
    public static readonly DependencyProperty InkBrushProperty = Register(nameof(InkBrush), typeof(Brush), Brushes.Black);

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(BarChart), new FrameworkPropertyMetadata(fallback, FrameworkPropertyMetadataOptions.AffectsRender));

    public ChartData? Data { get => (ChartData?)GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public Brush ABrush { get => (Brush)GetValue(ABrushProperty); set => SetValue(ABrushProperty, value); }
    public Brush BBrush { get => (Brush)GetValue(BBrushProperty); set => SetValue(BBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush TipBrush { get => (Brush)GetValue(TipBrushProperty); set => SetValue(TipBrushProperty, value); }
    public Brush InkBrush { get => (Brush)GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }

    private const double AxisWidth = 70, LabelHeight = 26, TopPad = 10;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Typeface Font = new("Segoe UI");
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private int _hover = -1;

    public BarChart()
    {
        MinHeight = 160;
        Cursor = Cursors.Arrow;
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) Grow(); };
    }

    private void Grow()
    {
        _hover = -1;
        if (Motion.Enabled) BeginAnimation(GrownProperty, Motion.To(1, 700, 0));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexAt(e.GetPosition(this).X);
        if (index == _hover) return;
        _hover = index;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        InvalidateVisual();
    }

    private int IndexAt(double x)
    {
        var count = Data?.A.Count ?? 0;
        if (count == 0 || x < AxisWidth) return -1;
        var slot = (ActualWidth - AxisWidth) / count;
        var i = (int)((x - AxisWidth) / slot);
        return i >= 0 && i < count ? i : -1;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // fundo transparente para o mouse funcionar em toda a área
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var data = Data;
        if (data is null || data.A.Count == 0 || ActualWidth < AxisWidth + 20) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var plotH = ActualHeight - LabelHeight - TopPad;
        var max = Math.Max(data.A.DefaultIfEmpty(0).Max(), data.B?.DefaultIfEmpty(0).Max() ?? 0);
        var top = NiceTop(max);
        var gridPen = new Pen(GridBrush, 1) { DashStyle = new DashStyle([3, 3], 0) };
        gridPen.Freeze();

        // Grade e valores do eixo
        for (var g = 0; g <= 4; g++)
        {
            var y = TopPad + plotH - plotH * g / 4;
            dc.DrawLine(gridPen, new Point(AxisWidth, Math.Round(y) + 0.5), new Point(ActualWidth, Math.Round(y) + 0.5));
            var text = Text(Short(top * g / 4), 11, TextBrush, Font, dpi);
            dc.DrawText(text, new Point(AxisWidth - 10 - text.Width, y - text.Height / 2));
        }

        var grown = (double)GetValue(GrownProperty);
        var count = data.A.Count;
        if (_hover >= count) _hover = -1;
        var slot = (ActualWidth - AxisWidth) / count;
        var hasB = data.B is not null;
        var groupW = Math.Min(slot * 0.72, hasB ? 56 : 34);
        var barW = hasB ? groupW / 2 - 1 : groupW;
        var radius = Math.Min(5, barW / 2);

        if (_hover >= 0)
            dc.DrawRoundedRectangle(GridBrush, null, new Rect(AxisWidth + _hover * slot + 2, TopPad, slot - 4, plotH), 6, 6);

        // Só os rótulos que cabem (ex.: mês com 31 dias)
        var every = (int)Math.Ceiling(count / Math.Max(1, (ActualWidth - AxisWidth) / 46));
        for (var i = 0; i < count; i++)
        {
            var left = AxisWidth + i * slot + (slot - groupW) / 2;
            if (hasB) Bar(dc, i < data.B!.Count ? data.B[i] : 0, left, barW, radius, top, plotH, BBrush, grown);
            Bar(dc, data.A[i], hasB ? left + barW + 2 : left, barW, radius, top, plotH, ABrush, grown);

            if (i % every == 0 || i == _hover)
            {
                var label = Text(data.Labels[i], 11, i == _hover ? InkBrush : TextBrush, i == _hover ? Bold : Font, dpi);
                dc.DrawText(label, new Point(AxisWidth + i * slot + (slot - label.Width) / 2, TopPad + plotH + 6));
            }
        }

        if (_hover >= 0) Tip(dc, data, _hover, slot, plotH, dpi);
    }

    private static void Bar(DrawingContext dc, double value, double x, double w, double r, double top, double plotH, Brush brush, double grown)
    {
        if (value <= 0 || top <= 0) return;
        var h = Math.Max(3, plotH * value / top) * grown;
        dc.DrawRoundedRectangle(brush, null, new Rect(x, TopPad + plotH - h, w, h), r, r);
    }

    /// <summary>Balão com os valores da coluna sob o mouse.</summary>
    private void Tip(DrawingContext dc, ChartData data, int i, double slot, double plotH, double dpi)
    {
        var lines = new List<(string Text, Brush Dot)>
        {
            ($"{data.AName}: {data.A[i].ToString("C", PtBr)}", ABrush)
        };
        if (data.B is not null && i < data.B.Count)
            lines.Add(($"{data.BName}: {data.B[i].ToString("C", PtBr)}", BBrush));

        var title = Text(data.Tips is not null && i < data.Tips.Count ? data.Tips[i] : data.Labels[i], 12, InkBrush, Bold, dpi);
        var texts = lines.Select(l => Text(l.Text, 12, InkBrush, Font, dpi)).ToList();
        var w = Math.Max(title.Width, texts.Max(t => t.Width) + 16) + 24;
        var h = 14 + title.Height + texts.Sum(t => t.Height + 4) + 8;
        var x = AxisWidth + i * slot + slot / 2 + 12;
        if (x + w > ActualWidth) x = AxisWidth + i * slot + slot / 2 - w - 12;
        var y = TopPad + 4;

        var border = new Pen(GridBrush, 1);
        dc.DrawRoundedRectangle(TipBrush, border, new Rect(x, y, w, h), 10, 10);
        dc.DrawText(title, new Point(x + 12, y + 8));
        var ty = y + 12 + title.Height;
        for (var k = 0; k < texts.Count; k++)
        {
            dc.DrawRoundedRectangle(lines[k].Dot, null, new Rect(x + 12, ty + texts[k].Height / 2 - 4, 8, 8), 2, 2);
            dc.DrawText(texts[k], new Point(x + 28, ty));
            ty += texts[k].Height + 4;
        }
    }

    private static FormattedText Text(string text, double size, Brush brush, Typeface face, double dpi) =>
        new(text, PtBr, FlowDirection.LeftToRight, face, size, brush, dpi);

    /// <summary>Topo do eixo com 4 marcas redondas (ex.: máximo 50 → 20, 40, 60, 80).</summary>
    private static double NiceTop(double max)
    {
        if (max <= 0) return 100;
        var raw = max / 4;
        var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 })
            if (step * mag >= raw) return Math.Max(4, step * mag * 4);
        return 40 * mag;
    }

    private static string Short(double v) => v switch
    {
        >= 1_000_000 => $"R$ {(v / 1_000_000).ToString("0.#", PtBr)} mi",
        >= 1_000 => $"R$ {(v / 1_000).ToString("0.#", PtBr)} mil",
        _ => $"R$ {v.ToString("0", PtBr)}"
    };
}
