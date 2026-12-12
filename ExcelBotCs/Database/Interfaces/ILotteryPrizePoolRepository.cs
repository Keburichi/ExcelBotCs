using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotteryPrizePoolRepository : IBaseRepository<LotteryPrize>, IIndexedRepository
{
    /// <summary>Prizes still waiting for a winner.</summary>
    Task<List<LotteryPrize>> GetInPoolAsync();

    Task<List<LotteryPrize>> GetByAwardedRoundKeyAsync(LotteryRoundKey roundKey);

    /// <summary>How many prizes are still waiting for a winner.</summary>
    Task<int> CountInPoolAsync();

    /// <summary>
    ///     Awards a prize that is still in the pool, in one atomic update, recording who awarded it and when. A
    ///     <c>null</c> <paramref name="actorDiscordId" /> means the scheduled draw awarded it.
    /// </summary>
    /// <returns>The awarded prize, or <c>null</c> when it is missing or no longer in the pool.</returns>
    Task<LotteryPrize?> TryAwardAsync(string prizeId, ulong winnerDiscordId, string winnerName, LotteryRoundKey roundKey,
        ulong? actorDiscordId, DateTime awardedAtUtc);

    /// <summary>
    ///     Returns the given prizes to the pool and clears their award fields, but only those still awarded to
    ///     <paramref name="awardedToDiscordId" />.
    /// </summary>
    /// <returns>How many prizes went back to the pool.</returns>
    Task<long> ReturnToPoolAsync(IEnumerable<string> prizeIds, ulong awardedToDiscordId);

    /// <summary>Deletes a prize only while it is in the pool.</summary>
    /// <returns><c>true</c> when it was deleted.</returns>
    Task<bool> TryDeleteInPoolAsync(string prizeId);
}
