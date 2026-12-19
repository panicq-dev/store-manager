namespace StoreManager.Domain.Services;

public static class Metrics
{
    /// <summary>Variação percentual entre dois períodos. Retorna null quando a base é zero.</summary>
    public static decimal? PercentChange(decimal previous, decimal current) =>
        previous == 0 ? null : Math.Round((current - previous) / Math.Abs(previous) * 100m, 1);

    public static decimal SafeDivide(decimal a, decimal b) => b == 0 ? 0 : Math.Round(a / b, 2);

    /// <summary>Período anterior de mesma duração, usado na comparação automática.</summary>
    public static (DateOnly From, DateOnly To) PreviousPeriod(DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        return (from.AddDays(-days), from.AddDays(-1));
    }
}
