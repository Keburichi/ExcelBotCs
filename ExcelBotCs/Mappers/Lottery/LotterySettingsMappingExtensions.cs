using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The lottery settings DTOs (spec §8).</summary>
public static class LotterySettingsMappingExtensions
{
    public static LotterySettingsDto ToSettingsDto(this LotteryEffectiveSettings settings)
    {
        var (values, defaults) = (settings.Values, LotterySettingsValues.Defaults);

        return new LotterySettingsDto(
            values.RunDay,
            values.RunTime,
            values.RunTimezone,
            values.ReminderDay,
            values.ReminderTime,
            values.ReminderTimezone,
            values.RemindersEnabled,
            values.PauseAutomation,
            values.WinTemplate,
            values.NoWinTemplate,
            settings.Version,
            DiscordId(settings.UpdatedByDiscordId),
            settings.AutomationEnabled,
            settings.DryRun,
            settings.Status.Kind,
            settings.Status.Label,
            settings.BasePot,
            settings.WeeklyIncrement,
            settings.InvalidFields,
            new LotterySettingsDefaultsDto(defaults.RunDay, defaults.RunTime, defaults.RunTimezone,
                defaults.ReminderDay, defaults.ReminderTime, defaults.ReminderTimezone, defaults.WinTemplate,
                defaults.NoWinTemplate));
    }

    /// <summary>
    ///     The editable settings of a save request. The binder leaves a missing JSON property null on a record; the
    ///     validator turns the empty string into a per-field message, so a typo'd body is a typed 400 like any other
    ///     invalid field.
    /// </summary>
    public static LotterySettingsValues ToSettingsValues(this LotterySettingsSaveRequest request)
    {
        return new LotterySettingsValues(
            request.RunDay ?? string.Empty,
            request.RunTime ?? string.Empty,
            request.RunTimezone ?? string.Empty,
            request.ReminderDay ?? string.Empty,
            request.ReminderTime ?? string.Empty,
            request.ReminderTimezone ?? string.Empty,
            request.RemindersEnabled,
            request.PauseAutomation,
            request.WinTemplate ?? string.Empty,
            request.NoWinTemplate ?? string.Empty);
    }
}
