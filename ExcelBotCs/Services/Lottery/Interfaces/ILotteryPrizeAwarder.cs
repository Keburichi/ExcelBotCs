using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery.Interfaces;

/// <summary>
///     Hands the prize pool to a round's winner as part of the draw, so the announcement can name the items, and takes
///     them back when the round is voided.
/// </summary>
public interface ILotteryPrizeAwarder
{
    /// <summary>
    ///     The items a draw with <paramref name="winnerCount" /> winners would award, for a dry run that writes nothing:
    ///     the whole pool for a single winner, nothing otherwise.
    /// </summary>
    Task<IReadOnlyList<string>> PreviewItemsAsync(int winnerCount, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Awards every item in the pool to the round's single winner and lists it on the winner row. Idempotent, so a
    ///     resumed draw finishes what an interrupted one started. A round without a winner leaves the pool alone; a shared
    ///     win leaves it too and asks the admins to assign the items by hand.
    /// </summary>
    Task AwardPoolToWinnerAsync(LotteryRoundKey roundKey, ulong? actorDiscordId, CancellationToken cancellationToken = default);

    /// <summary>Returns every item awarded in the round to the pool and removes it from the round's winner rows.</summary>
    /// <returns>How many items went back to the pool.</returns>
    Task<long> ReturnRoundPrizesAsync(LotteryRoundKey roundKey, CancellationToken cancellationToken = default);
}
