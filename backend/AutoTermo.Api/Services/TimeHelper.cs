using System.Globalization;

namespace AutoTermo.Api.Services;

public static class TimeHelper
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] MonthsPtBr =
    [
        "JANEIRO", "FEVEREIRO", "MARÇO", "ABRIL", "MAIO", "JUNHO",
        "JULHO", "AGOSTO", "SETEMBRO", "OUTUBRO", "NOVEMBRO", "DEZEMBRO"
    ];

    public static TimeZoneInfo GetBrazilTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
            }
            catch
            {
                return TimeZoneInfo.Local;
            }
        }
    }

    public static DateTimeOffset NowBrazil()
        => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, GetBrazilTimeZone());

    public static string TodayDateString()
        => NowBrazil().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static (string Day, string Month, string Year) TodayPartsPtBr()
    {
        var now = NowBrazil();
        return (
            now.Day.ToString("00", CultureInfo.InvariantCulture),
            MonthsPtBr[now.Month - 1],
            now.Year.ToString(CultureInfo.InvariantCulture)
        );
    }

    public static string ToUpperPtBr(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpper(PtBr);
}
