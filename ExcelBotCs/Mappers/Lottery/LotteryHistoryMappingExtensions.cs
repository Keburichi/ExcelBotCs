using System.Globalization;
using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Services.Lottery.Records;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The member history page's DTOs (spec §5.8, §8).</summary>
public static class LotteryHistoryMappingExtensions
{
    public static LotteryHistoryPage ToHistoryPage(this LotteryHistoryPageResult page)
    {
        return new LotteryHistoryPage(
            page.Items.Select(ToHistoryItem).ToList(),
            page.NextCursor,
            new LotteryHistoryTotals(page.Totals.Winners, page.Totals.Draws, page.Totals.CurrentPot,
                page.Totals.LastDrawRoundKey));
    }

    public static LotteryHistoryItem ToHistoryItem(this LotteryHistoryWinnerRow item)
    {
        return new LotteryHistoryItem(
            item.Id,
            item.RoundKey,
            item.Date,
            item.DisplayName,
            item.DiscordId?.ToString(CultureInfo.InvariantCulture),
            item.AvatarUrl,
            item.Guess,
            item.GilPrize,
            item.PrizeItems);
    }
}
