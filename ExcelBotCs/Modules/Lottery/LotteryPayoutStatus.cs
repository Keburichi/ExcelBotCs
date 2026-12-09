using System.Text.Json.Serialization;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>Whether a winner's prize was handed over; see <see cref="LotteryWinner.PayoutStatus" />.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LotteryPayoutStatus>))]
public enum LotteryPayoutStatus
{
    [JsonStringEnumMemberName("pending")] Pending,
    [JsonStringEnumMemberName("paid")] Paid,
    [JsonStringEnumMemberName("forfeited")] Forfeited
}
