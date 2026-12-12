using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotterySettingsRepository : IBaseRepository<LotterySettings>, IIndexedRepository
{
    /// <summary>The single settings document, or <c>null</c> before the first save.</summary>
    Task<LotterySettings?> GetSingletonAsync();

    /// <summary>Creates the settings document or replaces it, keyed by <see cref="LotterySettings.SingletonKey" />.</summary>
    Task SaveAsync(LotterySettings settings);

    /// <summary>
    ///     Writes <see cref="LotterySettings.Values" />, <c>Version</c> and <c>UpdatedByDiscordId</c> of
    ///     <paramref name="settings" /> only if the stored document is still at <paramref name="expectedVersion" /> (0 or
    ///     no document for a first save). Scheduler bookkeeping such as <c>LastDryRunRoundKey</c> is left untouched.
    /// </summary>
    /// <returns><c>false</c> when another save won the race; the caller re-reads and recomputes.</returns>
    Task<bool> TrySaveAsync(LotterySettings settings, int expectedVersion);

    /// <summary>
    ///     Records the round key of the last scheduled dry-run tick. It upserts the singleton document (with the §7
    ///     defaults for a fresh deployment) so a dry-run week before the first admin save still leaves the marker.
    /// </summary>
    Task SetLastDryRunRoundKeyAsync(LotteryRoundKey roundKey);
}
