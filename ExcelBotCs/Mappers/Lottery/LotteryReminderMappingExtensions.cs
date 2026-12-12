using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The reminder opt-in DTOs (spec §5.7, §8).</summary>
public static class LotteryReminderMappingExtensions
{
    public static ReminderOptInDto ToOptInDto(this LotteryOptInRow row)
    {
        return new ReminderOptInDto(DiscordId(row.DiscordId), row.DisplayName, row.IsCurrentMember, row.IsEligible,
            row.OptedInAtUtc);
    }
}
