using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Services.Lottery.Records;

/// <summary>One rejected field on save, in the shape the admin API returns to the form.</summary>
public sealed record LotterySettingsValidationError(string Field, string Message);

/// <summary>
///     The effective settings every later ticket reads: the stored <see cref="Values" /> (validated, invalid fields
///     replaced by their defaults) merged with the deployment config that the scheduler and the draw need.
/// </summary>
public sealed record LotteryEffectiveSettings(
    LotterySettingsValues Values,
    int Version,
    ulong? UpdatedByDiscordId,
    bool AutomationEnabled,
    bool DryRun,
    long BasePot,
    long WeeklyIncrement,
    IReadOnlyList<string> InvalidFields)
{
    /// <summary>Live / Dry run / Paused / Disabled, derived from the flags above.</summary>
    public LotteryAutomationStatus Status =>
        LotteryAutomationStatus.Derive(AutomationEnabled, DryRun, Values.PauseAutomation);
}
