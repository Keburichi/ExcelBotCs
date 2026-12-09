using ExcelBotCs.Services.Discord.Interfaces;

namespace ExcelBotCs.Services.Lottery;

/// <summary>
///     The log-channel notice an audited lottery action leaves (spec §7, §11). The stored row — settings history,
///     ledger entry, payout fields — is the record of truth; the notice is best effort and never undoes the change.
/// </summary>
public static class LotteryAuditNotice
{
    public static async Task PostAsync(IDiscordMessageService messages, ILogger logger, string notice)
    {
        try
        {
            await messages.PostInLogChannelAsync(notice);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "A lottery audit notice could not be posted: {Notice}", notice);
        }
    }

    /// <summary>How a notice names the acting admin; the scheduler and other automatic changes are "system".</summary>
    public static string Actor(ulong? actorDiscordId)
    {
        return actorDiscordId is { } discordId && discordId != 0 ? $"<@{discordId}>" : "system";
    }
}
