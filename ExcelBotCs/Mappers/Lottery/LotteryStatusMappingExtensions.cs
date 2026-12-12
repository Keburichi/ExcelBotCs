using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The admin Overview's DTOs (spec §8).</summary>
public static class LotteryStatusMappingExtensions
{
    public static LotteryAdminStatusResponse ToStatusDto(this LotteryAdminStatusResult status, DiscordBotOptions discord,
        string webBaseUrl)
    {
        var automation = status.Automation;
        var settings = status.Settings;
        var snapshot = status.Snapshot;

        return new LotteryAdminStatusResponse(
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

    public static LotteryAdminDeploymentDto ToDeploymentDto(this DiscordBotOptions discord, string webBaseUrl)
    {
        return new LotteryAdminDeploymentDto(
            DiscordId(discord.LotteryChannel),
            DiscordId(discord.LotteryMemberRoleId),
            DiscordId(discord.LotteryCustomEmojiId),
            webBaseUrl);
    }

    public static LotteryAdminRoundDto? ToAdminRoundDto(this LotteryRound? round)
    {
        if (round is null) return null;

        return new LotteryAdminRoundDto(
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

    public static LotteryAdminSettingsChangeDto? ToSettingsChangeDto(this LotterySettingsChange? change)
    {
        return change is null
            ? null
            : new LotteryAdminSettingsChangeDto(change.Version, change.ChangedAtUtc, DiscordId(change.ActorDiscordId),
                change.Fields);
    }
}
