namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One <c>PUT /api/lottery/admin/settings</c> body: the whole admin-editable set, because save is the only commit
///     (§5.9). <see cref="ResetTemplates" /> restores the §5.6 default copy regardless of the template fields, so the
///     page's "Reset to default" cannot be defeated by stale editor text.
/// </summary>
public sealed record LotterySettingsSaveRequest(
    string RunDay,
    string RunTime,
    string RunTimezone,
    string ReminderDay,
    string ReminderTime,
    string ReminderTimezone,
    bool RemindersEnabled,
    bool PauseAutomation,
    string WinTemplate,
    string NoWinTemplate,
    bool ResetTemplates);
