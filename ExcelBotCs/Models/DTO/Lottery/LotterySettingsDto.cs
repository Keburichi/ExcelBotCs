namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The settings form as the page pre-fills it (spec §5.9 "Schedule &amp; reminders" and "Messages"). It carries
///     the admin-editable fields, the read-only automation flags the status pill and the form headings show, the
///     version/actor of the stored document, the template defaults for "Reset to default" and the fields the stored
///     document had to repair, so the page can flag a degraded settings document.
/// </summary>
public sealed record LotterySettingsDto(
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
    int Version,
    string? UpdatedByDiscordId,
    bool AutomationEnabled,
    bool DryRun,
    string AutomationStatus,
    string AutomationLabel,
    long BasePot,
    long WeeklyIncrement,
    IReadOnlyList<string> InvalidFields,
    LotterySettingsDefaultsDto Defaults);
