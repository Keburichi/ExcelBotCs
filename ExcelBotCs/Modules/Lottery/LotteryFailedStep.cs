using System.Text.Json.Serialization;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>The step of a run that failed; see <see cref="LotteryRound.FailedStep" />.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LotteryFailedStep>))]
public enum LotteryFailedStep
{
    [JsonStringEnumMemberName("draw")] Draw,
    [JsonStringEnumMemberName("announcement")] Announcement,
    [JsonStringEnumMemberName("cleanup")] Cleanup
}
