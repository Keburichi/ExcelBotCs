using System.Globalization;
using ExcelBotCs.Models.Database;

namespace ExcelBotCs.Extensions;

public static class MemberExtensions
{
    /// <summary>
    ///     The member's Discord id as a snowflake. <see cref="Member.DiscordId" /> is stored as a string; a missing,
    ///     malformed or zero id is <c>null</c> rather than an exception or a fake user 0.
    /// </summary>
    public static ulong? GetDiscordSnowflake(this Member? member)
    {
        return ulong.TryParse(member?.DiscordId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0
            ? id
            : null;
    }
}
