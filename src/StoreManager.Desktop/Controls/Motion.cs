using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace StoreManager.Desktop.Controls;

/// <summary>Animações das telas, ligadas direto no XAML. Com os efeitos de animação do Windows desligados, elas não rodam (os toques de botão em Styles.xaml continuam).</summary>
public static class Motion
{
    private static readonly IEasingFunction Ease = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction Spring = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });

    private static IEasingFunction Frozen(EasingFunctionBase ease) { ease.Freeze(); return ease; }

    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static DoubleAnimation To(double to, int ms, double? from = null, int delay = 0, bool spring = false) =>
        new() { From = from, To = to, Duration = TimeSpan.FromMilliseconds(ms), BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = spring ? Spring : Ease };

    // ---------- Enter: aparece subindo, depois da espera em ms ----------
    public static readonly DependencyProperty EnterProperty = Attach<int>("Enter", -1, (d, e) =>
    {
        if (d is not FrameworkElement el || (int)e.OldValue >= 0) return;
        el.IsVisibleChanged += (_, v) => { if (v.NewValue is true) Rise(el, GetEnter(el)); };
    });
    public static int GetEnter(DependencyObject d) => (int)d.GetValue(EnterProperty);
    public static void SetEnter(DependencyObject d, int value) => d.SetValue(EnterProperty, value);

    // ---------- Stagger: itens de lista entram um depois do outro ----------
    public static readonly DependencyProperty StaggerProperty = Attach<bool>("Stagger", false, (d, e) =>
    {
        if (d is not FrameworkElement el || e.NewValue is not true) return;
        el.Loaded += (_, _) =>
        {
            var container = VisualTreeHelper.GetParent(el);
            var index = container is null ? 0 : ItemsControl.ItemsControlFromItemContainer(container)?.ItemContainerGenerator.IndexFromContainer(container) ?? 0;
            Rise(el, Math.Clamp(index, 0, 12) * 30);
        };
    });
    public static bool GetStagger(DependencyObject d) => (bool)d.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject d, bool value) => d.SetValue(StaggerProperty, value);

    public static void Rise(FrameworkElement el, int delay)
    {
        if (!Enabled) return;
        var move = new TranslateTransform();
        el.RenderTransform = move;
        var fade = To(1, 260, 0, delay);
        fade.FillBehavior = FillBehavior.Stop;
        if (delay > 0)
        {
            el.Opacity = 0; // escondido até chegar a vez dele
            fade.Completed += (_, _) => el.Opacity = 1;
        }
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        move.BeginAnimation(TranslateTransform.YProperty, To(0, 340, 18, delay));
    }

    // ---------- Pulse: dá um pulinho quando o valor ligado muda ----------
    public static readonly DependencyProperty PulseProperty = Attach<object?>("Pulse", null, (d, _) =>
    {
        if (d is FrameworkElement { IsLoaded: true } el) Pop(el);
    });
    public static object? GetPulse(DependencyObject d) => d.GetValue(PulseProperty);
    public static void SetPulse(DependencyObject d, object? value) => d.SetValue(PulseProperty, value);

    public static void Pop(FrameworkElement el)
    {
        if (!Enabled) return;
        var scale = new ScaleTransform();
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = scale;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, To(1, 380, 1.22, spring: true));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, To(1, 380, 1.22, spring: true));
    }

    // ---------- Swap: entra de novo quando o conteúdo troca (ex.: outro cliente escolhido) ----------
    public static readonly DependencyProperty SwapProperty = Attach<object?>("Swap", null, (d, e) =>
    {
        if (d is FrameworkElement { IsLoaded: true } el && e.NewValue is not null) Rise(el, 0);
    });
    public static object? GetSwap(DependencyObject d) => d.GetValue(SwapProperty);
    public static void SetSwap(DependencyObject d, object? value) => d.SetValue(SwapProperty, value);

    // ---------- Money: o valor em reais corre até o número novo ----------
    public static readonly DependencyProperty MoneyProperty = Attach<double>("Money", double.NaN, (d, e) =>
    {
        if (d is not TextBlock text) return;
        var to = (double)e.NewValue;
        var from = (double)text.GetValue(ShownProperty);
        if (double.IsNaN(to) || !Enabled)
        {
            text.BeginAnimation(ShownProperty, null);
            text.SetValue(ShownProperty, to);
        }
        else text.BeginAnimation(ShownProperty, To(to, 450, double.IsNaN(from) ? 0 : from));
    });
    public static double GetMoney(DependencyObject d) => (double)d.GetValue(MoneyProperty);
    public static void SetMoney(DependencyObject d, double value) => d.SetValue(MoneyProperty, value);

    private static readonly DependencyProperty ShownProperty = Attach<double>("Shown", double.NaN, (d, e) =>
    {
        var value = (double)e.NewValue;
        ((TextBlock)d).Text = double.IsNaN(value) ? string.Empty : value.ToString("C");
    });

    // ---------- Fraction: barra que cresce até a parte dela (0 a 1) ----------
    public static readonly DependencyProperty FractionProperty = Attach<double>("Fraction", double.NaN, (d, e) =>
    {
        if (d is not FrameworkElement el || double.IsNaN((double)e.NewValue)) return; // NaN: a tela está saindo
        if (el.RenderTransform is not ScaleTransform { IsFrozen: false } scale) el.RenderTransform = scale = new ScaleTransform(0, 1);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, To((double)e.NewValue, Enabled ? 700 : 0));
    });
    public static double GetFraction(DependencyObject d) => (double)d.GetValue(FractionProperty);
    public static void SetFraction(DependencyObject d, double value) => d.SetValue(FractionProperty, value);

    private static DependencyProperty Attach<T>(string name, T fallback, PropertyChangedCallback changed) =>
        DependencyProperty.RegisterAttached(name, typeof(T), typeof(Motion), new PropertyMetadata(fallback, changed));
}
