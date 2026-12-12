using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery.Interfaces;

/// <summary>
///     Reads and writes the singleton <c>lottery_settings</c> document. Everything the scheduler, the reminder, the
///     announcement and the admin page need comes from <see cref="GetEffectiveAsync" />, which merges the stored
///     document (validated and repaired) with the deployment config, so no caller has to re-implement precedence.
/// </summary>
public interface ILotterySettingsService
{
    /// <summary>
    ///     The effective settings: env &gt; stored &gt; defaults. A missing document yields the §7 defaults; a stored
    ///     value that fails validation is replaced by its default and reported in
    ///     <see cref="LotteryEffectiveSettings.InvalidFields" />. Never throws for bad stored data.
    /// </summary>
    Task<LotteryEffectiveSettings> GetEffectiveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Validates and stores an admin settings change, bumping <see cref="LotterySettings.Version" />, recording
    ///     the actor and writing one <c>lottery_settings_history</c> row. A rejected change writes nothing. A change
    ///     that would not alter the effective settings writes nothing either (code
    ///     <see cref="LotteryCommandCode.Unchanged" />). The Discord audit notice is best effort: a failed post never fails the save.
    /// </summary>
    Task<LotteryCommandResult<LotteryEffectiveSettings>> SaveAsync(LotterySettingsValues values, ulong? actorDiscordId,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     The round key of the last scheduled dry-run tick, or <c>null</c>. The planner treats that slot as satisfied, so
    ///     promoting a dry-run deployment does not replay the previewed week live (§12 step 7).
    /// </summary>
    Task<LotteryRoundKey?> GetLastDryRunRoundKeyAsync(CancellationToken cancellationToken = default);

    /// <summary>Persists the dry-run marker after a scheduled dry-run tick; it is not an audited settings change.</summary>
    Task MarkDryRunRoundAsync(LotteryRoundKey roundKey, CancellationToken cancellationToken = default);
}
