using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotteryEntryRepository : IBaseRepository<LotteryEntry>, IIndexedRepository
{
    Task<List<LotteryEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey);

    Task<List<LotteryEntry>> GetByRoundKeyAndDiscordIdAsync(LotteryRoundKey roundKey, ulong discordId);

    Task<List<LotteryEntry>> GetByDiscordIdAsync(ulong discordId);

    /// <summary>
    ///     Inserts the entry if no entry with the same <c>(RoundKey, DiscordId, Number)</c> exists. The unique index
    ///     backs this up. Used by the archive backfill, which must be safe to run more than once.
    /// </summary>
    /// <returns><c>true</c> when the entry was created, <c>false</c> when it was already present.</returns>
    Task<bool> AddIfMissingAsync(LotteryEntry entry);

    /// <summary>
    ///     <see cref="AddIfMissingAsync" /> for a whole guess set in one unordered bulk write. An entry without a
    ///     <c>DateCreated</c> gets the write instant.
    /// </summary>
    /// <returns>How many entries were created; the rest were already present.</returns>
    Task<int> AddManyIfMissingAsync(IEnumerable<LotteryEntry> entries);

    /// <summary>The entries of one round that guessed <paramref name="number" />, oldest first (then by id).</summary>
    Task<List<LotteryEntry>> GetByRoundKeyAndNumberAsync(LotteryRoundKey roundKey, int number);

    /// <summary>
    ///     Removes the frozen guess set of one round. A voided round re-run for the same date (spec §5.1 "Redo") must
    ///     draw from the guesses that exist now, not from the guess set its voided attempt froze.
    /// </summary>
    Task<long> DeleteByRoundKeyAsync(LotteryRoundKey roundKey);
}
