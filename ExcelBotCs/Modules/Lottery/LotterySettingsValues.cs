namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     The admin-editable lottery settings (spec §7 "Operational settings"): exactly the fields the admin page saves,
///     stored as the <c>Values</c> subdocument of <see cref="LotterySettings" />, so a save is one <c>$set</c> and the
///     audit diff is one pass over these properties. Deployment config (base pot, weekly increment, channel ids, the
///     automation kill switch) is deliberately absent.
/// </summary>
public sealed record LotterySettingsValues(
    string RunDay,
    string RunTime,
    string RunTimezone,
    string ReminderDay,
    string ReminderTime,
    string ReminderTimezone,
    bool RemindersEnabled,
    bool PauseAutomation,
    string WinTemplate,
    string NoWinTemplate)
{
    /// <summary>What a fresh install starts from, and what a stored value that fails validation falls back to.</summary>
    public static readonly LotterySettingsValues Defaults = new(
        LotterySettingsDefaults.RunDay,
        LotterySettingsDefaults.RunTime,
        LotterySettingsDefaults.RunTimezone,
        LotterySettingsDefaults.ReminderDay,
        LotterySettingsDefaults.ReminderTime,
        LotterySettingsDefaults.ReminderTimezone,
        LotterySettingsDefaults.RemindersEnabled,
        LotterySettingsDefaults.PauseAutomation,
        LotterySettingsDefaults.WinTemplate,
        LotterySettingsDefaults.NoWinTemplate);
}
