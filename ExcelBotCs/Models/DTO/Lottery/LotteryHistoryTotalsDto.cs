using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The summary numbers above the timeline: rows recorded (a shared draw counts twice), distinct draws, the current
///     pot and the newest round.
/// </summary>
public sealed record LotteryHistoryTotalsDto(int Winners, int Draws, long CurrentPot, LotteryRoundKey? LastDrawRoundKey);
