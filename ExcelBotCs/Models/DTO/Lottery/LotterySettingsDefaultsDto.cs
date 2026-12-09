namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The defaults every reset action on the page restores; template copy included.</summary>
public sealed record LotterySettingsDefaultsDto(
    string RunDay,
    string RunTime,
    string RunTimezone,
    string ReminderDay,
    string ReminderTime,
    string ReminderTimezone,
    string WinTemplate,
    string NoWinTemplate);
