using ExcelBotCs.Database;
using ExcelBotCs.Models.Database;
using ExcelBotCs.Utilities;
using MongoDB.Bson.Serialization.Attributes;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     A non-Gil prize item. Items are indivisible: an awarded prize is assigned to exactly one winner or stays
///     in the pool. Gil prizes are tracked on <see cref="LotteryWinner" />, not here.
/// </summary>
public class LotteryPrize : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    [BsonSerializer(typeof(WireValueEnumSerializer<LotteryPrizePoolStatus>))]
    public LotteryPrizePoolStatus Status { get; set; } = LotteryPrizePoolStatus.InPool;
    public ulong? AwardedToDiscordId { get; set; }
    public string? AwardedToName { get; set; }
    public LotteryRoundKey? AwardedRoundKey { get; set; }
    public ulong? AwardedByDiscordId { get; set; }
    public DateTime? AwardedAt { get; set; }
    public ulong? AddedByDiscordId { get; set; }
    public DateTime AddedAt { get; set; }
}
