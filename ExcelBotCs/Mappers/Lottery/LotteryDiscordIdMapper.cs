using System.Globalization;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>
///     Discord ids leave the admin API as strings: a snowflake loses precision if a browser parses it as a number. A
///     missing id is <c>"0"</c>.
/// </summary>
internal static class LotteryDiscordIdMapper
{
    public static string DiscordId(ulong? id)
    {
        return (id ?? 0).ToString(CultureInfo.InvariantCulture);
    }
}
