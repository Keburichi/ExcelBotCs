using System.Text.Json.Serialization;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>Whether a non-Gil prize is still in the pool; see <see cref="LotteryPrize.Status" />.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LotteryPrizePoolStatus>))]
public enum LotteryPrizePoolStatus
{
    [JsonStringEnumMemberName("in-pool")] InPool,
    [JsonStringEnumMemberName("awarded")] Awarded
}
