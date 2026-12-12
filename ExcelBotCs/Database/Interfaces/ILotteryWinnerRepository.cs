using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

/// <summary>
///     A position in the winner timeline. It is the last row of the previous page — round key, creation instant and
///     id — so the next page starts strictly after it. The id is the final tie-breaker, which is what keeps the two
///     winners of a shared draw (same round, same instant) together instead of skipping or repeating one.
/// </summary>
public sealed record LotteryWinnerPageAnchor(LotteryRoundKey RoundKey, DateTime DateCreatedUtc, string Id)
{
    /// <summary>Whether a decoded anchor names a position the timeline order can serve.</summary>
    public bool IsUsable() => !RoundKey.IsEmpty && DateCreatedUtc.Kind == DateTimeKind.Utc &&
                              KeysetCursor.IsDocumentId(Id);

    public static LotteryWinnerPageAnchor Of(LotteryWinner winner) => new(winner.RoundKey, winner.DateCreated, winner.Id);
}

/// <summary>The summary numbers of the member history page: rows, distinct draws and the newest round.</summary>
public sealed record LotteryWinnerHistoryCounts(int Winners, int Draws, LotteryRoundKey? NewestRoundKey);

public interface ILotteryWinnerRepository : IBaseRepository<LotteryWinner>, IIndexedRepository
{
    Task<List<LotteryWinner>> GetByRoundKeyAsync(LotteryRoundKey roundKey);

    /// <summary>
    ///     The newest winners across rounds, ordered by <c>RoundKey</c> descending then creation order. Two winners
    ///     of a shared draw both appear. This is the last-five read path.
    /// </summary>
    Task<List<LotteryWinner>> GetLatestAsync(int limit);

    /// <summary>
    ///     One page of the member history timeline (spec §5.8): newest <c>RoundKey</c> first, then creation order and
    ///     id within the round. <paramref name="after" /> is the previous page's last row, or <c>null</c> for the
    ///     first page. Ordering and filter agree exactly, so a shared draw is neither split nor duplicated.
    /// </summary>
    Task<List<LotteryWinner>> GetHistoryPageAsync(LotteryWinnerPageAnchor? after, int limit);

    /// <summary>The collection totals: how many winners are recorded and across how many distinct draws.</summary>
    Task<LotteryWinnerHistoryCounts> GetHistoryCountsAsync();

    /// <summary>
    ///     Inserts a winner unless the same <c>(RoundKey, DiscordId, Guess)</c> row already exists, so a retried draw
    ///     resumes its winner writes instead of paying a winner twice.
    /// </summary>
    /// <returns><c>true</c> when the row was created, <c>false</c> when it was already present.</returns>
    Task<bool> AddIfMissingAsync(LotteryWinner winner);

    /// <summary>How many winners are in one payout state; the admin Overview shows the pending count.</summary>
    Task<int> CountByPayoutStatusAsync(LotteryPayoutStatus payoutStatus);

    /// <summary>
    ///     One page of the admin payouts table, newest round first, optionally restricted to one payout status. It uses
    ///     the same total ordering and keyset filter as the member timeline, so a shared draw is never split when the
    ///     page boundary falls between its two rows.
    /// </summary>
    Task<List<LotteryWinner>> GetPayoutPageAsync(LotteryPayoutStatus? payoutStatus, LotteryWinnerPageAnchor? after, int limit);

    /// <summary>
    ///     Removes the winner rows of one round. A voided round re-run for the same date (spec §5.1 "Redo") must pay and
    ///     announce the winners of the new draw, not the voided attempt's rows.
    /// </summary>
    Task<long> DeleteByRoundKeyAsync(LotteryRoundKey roundKey);

    /// <summary>
    ///     Moves a winner's payout from <paramref name="expectedStatus" /> to <paramref name="newStatus" /> in one
    ///     atomic update, recording actor, time and note and pulling <paramref name="removeBonusItems" /> from
    ///     <c>BonusItems</c>.
    /// </summary>
    /// <returns>The updated winner, or <c>null</c> when it is missing or no longer in the expected state.</returns>
    Task<LotteryWinner?> TrySetPayoutAsync(string id, LotteryRoundKey roundKey, LotteryPayoutStatus expectedStatus,
        LotteryPayoutStatus newStatus, ulong actorDiscordId, DateTime atUtc, string? note,
        IReadOnlyCollection<string> removeBonusItems);

    /// <summary>Adds a prize item to a winner that is not forfeited (stored in <c>BonusItems</c>); a name already present is not added twice.</summary>
    /// <returns>The updated winner, or <c>null</c> when it is missing or forfeited.</returns>
    Task<LotteryWinner?> TryAddPrizeItemAsync(string id, LotteryRoundKey roundKey, string prizeItem);

    /// <summary>Pulls the given prize items from every winner of one round, when a void hands them back to the pool.</summary>
    /// <returns>How many winner rows changed.</returns>
    Task<long> RemovePrizeItemsAsync(LotteryRoundKey roundKey, IReadOnlyCollection<string> prizeItems);
}
