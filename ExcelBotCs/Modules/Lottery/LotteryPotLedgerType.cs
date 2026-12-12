using System.Text.Json.Serialization;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>What moved the pot; see <see cref="LotteryPotLedgerEntry.Type" />.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LotteryPotLedgerType>))]
public enum LotteryPotLedgerType
{
    [JsonStringEnumMemberName("reset")] Reset,
    [JsonStringEnumMemberName("weekly_increment")] WeeklyIncrement,
    [JsonStringEnumMemberName("riddle")] Riddle,
    [JsonStringEnumMemberName("donation")] Donation,
    [JsonStringEnumMemberName("correction")] Correction,
    [JsonStringEnumMemberName("payout")] Payout,

    /// <summary>A type an admin named in free text; the name is <see cref="LotteryPotLedgerEntry.CustomType" />.</summary>
    [JsonStringEnumMemberName("custom")] Custom
}
