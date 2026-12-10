using System.Globalization;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>
///     The admin page's DTOs (spec §8). Discord ids leave as strings: a snowflake loses precision if a browser parses
///     it as a number.
/// </summary>
public static class LotteryAdminMappingExtensions
{
    public static LotteryAdminStatus ToStatusDto(this LotteryAdminStatusResult status, DiscordBotOptions discord,
        string webBaseUrl)
    {
        var automation = status.Automation;
        var settings = status.Settings;
        var snapshot = status.Snapshot;

        return new LotteryAdminStatus(
            automation.Kind,
            automation.Label,
            automation.SchedulerEnabled,
            settings.AutomationEnabled,
            settings.DryRun,
            settings.Values.PauseAutomation,
            snapshot.IsDegraded,
            snapshot.PendingRound is not null,
            snapshot.Pot,
            status.PendingPayouts,
            status.PoolPrizes,
            status.OptedIn,
            status.EligibleReminders,
            settings.Values.RemindersEnabled,
            snapshot.LatestRound.ToAdminRoundDto(),
            snapshot.PendingRound.ToAdminRoundDto(),
            snapshot.NextRunAtUtc,
            snapshot.NextRoundKey,
            snapshot.LastError,
            discord.ToDeploymentDto(webBaseUrl),
            status.LastSettingsChange.ToSettingsChangeDto(),
            settings.InvalidFields);
    }

    public static LotteryAdminDeployment ToDeploymentDto(this DiscordBotOptions discord, string webBaseUrl)
    {
        return new LotteryAdminDeployment(
            DiscordId(discord.LotteryChannel),
            DiscordId(discord.LotteryMemberRoleId),
            DiscordId(discord.LotteryCustomEmojiId),
            webBaseUrl);
    }

    public static IReadOnlyList<LotteryFieldError> ToFieldErrors<T>(this LotteryCommandResult<T> result)
    {
        return result.Errors.Select(error => new LotteryFieldError(error.Field, error.Message)).ToList();
    }

    public static LotteryLedgerEntryDto ToLedgerEntryDto(this LotteryPotLedgerEntry entry)
    {
        return new LotteryLedgerEntryDto(
            entry.Id,
            entry.RoundKey,
            entry.Type,
            entry.Amount,
            entry.Reason,
            DiscordId(entry.ActorDiscordId),
            entry.BalanceAfter,
            entry.IdempotencyKey,
            entry.DateCreated);
    }

    public static PrizeResponse ToPrizeResponse<T>(this LotteryCommandResult<T> result, LotteryPrize? prize,
        LotteryPayoutRow? winner)
    {
        return new PrizeResponse(result.Success, result.Code, result.Message, prize?.ToPrizePoolItem(),
            winner?.ToPayoutDto(), result.ToFieldErrors());
    }

    public static PrizePoolItem ToPrizePoolItem(this LotteryPrize prize)
    {
        return new PrizePoolItem(
            prize.Id,
            prize.Name,
            prize.Status,
            DiscordId(prize.AwardedToDiscordId),
            prize.AwardedToName,
            prize.AwardedRoundKey,
            DiscordId(prize.AddedByDiscordId),
            prize.AddedAt);
    }

    public static LotteryPayoutDto ToPayoutDto(this LotteryPayoutRow row)
    {
        return new LotteryPayoutDto(
            row.Id,
            row.RoundKey,
            DiscordId(row.DiscordId),
            row.DisplayName,
            row.Guess,
            row.GilPrize,
            row.Items,
            row.PayoutStatus,
            DiscordId(row.PayoutActorDiscordId),
            row.PayoutAt,
            row.PayoutNote);
    }

    public static ReminderOptInDto ToOptInDto(this LotteryOptInRow row)
    {
        return new ReminderOptInDto(DiscordId(row.DiscordId), row.DisplayName, row.IsCurrentMember, row.IsEligible,
            row.OptedInAtUtc);
    }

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

    public static LotteryAdminRound? ToAdminRoundDto(this LotteryRound? round)
    {
        if (round is null) return null;

        return new LotteryAdminRound(
            round.RoundKey,
            round.Status,
            round.ScheduledAt,
            round.RunAt,
            round.WinningNumber,
            round.PotBefore,
            round.PotAfter,
            round.FailedStep,
            round.Attempts,
            round.NextRetryAt,
            round.LastError,
            round.AnnouncementMessageId);
    }

    public static LotteryAdminSettingsChange? ToSettingsChangeDto(this LotterySettingsChange? change)
    {
        return change is null
            ? null
            : new LotteryAdminSettingsChange(change.Version, change.ChangedAtUtc, DiscordId(change.ActorDiscordId),
                change.Fields);
    }

    private static string DiscordId(ulong? id)
    {
        return (id ?? 0).ToString(CultureInfo.InvariantCulture);
    }
}
