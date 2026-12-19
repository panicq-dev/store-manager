namespace StoreManager.Api.Common;

public sealed class StoreClockOptions
{
    /// <summary>Fuso horário da loja (IANA), usado para "dia de movimento" e horários dos relatórios.</summary>
    public string TimeZone { get; set; } = "America/Sao_Paulo";
}

public sealed class StoreClock
{
    private readonly TimeZoneInfo _tz;
    private readonly TimeProvider _time;

    public StoreClock(Microsoft.Extensions.Options.IOptions<StoreClockOptions> options, TimeProvider time)
    {
        _time = time;
        _tz = TimeZoneInfo.TryFindSystemTimeZoneById(options.Value.TimeZone, out var tz) ? tz : TimeZoneInfo.Local;
    }

    public DateTimeOffset UtcNow => _time.GetUtcNow();
    public DateTimeOffset LocalNow => TimeZoneInfo.ConvertTime(UtcNow, _tz);
    public DateOnly Today => DateOnly.FromDateTime(LocalNow.DateTime);

    public DateTimeOffset ToLocal(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, _tz);
    public DateOnly LocalDate(DateTimeOffset value) => DateOnly.FromDateTime(ToLocal(value).DateTime);
}
