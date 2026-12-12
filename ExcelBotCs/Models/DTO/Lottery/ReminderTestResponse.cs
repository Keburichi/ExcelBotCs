using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The outcome of <c>POST /api/lottery/admin/reminders/test</c>: the reminder's typed disposition. It is delivered to
///     the requesting admin only — never the channel and never the audience — so <see cref="Recipients" /> counts who the
///     real post would ping, not who received the test.
/// </summary>
public sealed record ReminderTestResponse(
    bool Posted,
    string Disposition,
    string Message,
    LotteryRoundKey? RoundKey,
    int Recipients);
