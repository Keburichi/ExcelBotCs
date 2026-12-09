using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotteryGuessRepository : IBaseRepository<LotteryGuess>
{
    Task<List<LotteryGuess>> GetByDiscordIdAsync(ulong discordId);
    Task DeleteByDiscordIdAndNumberAsync(ulong discordId, int number);
    Task DeleteAllAsync();

    /// <summary>
    ///     Deletes the live guesses a round froze into <paramref name="entries" /> (same member, number and guess
    ///     time). A guess made after the freeze belongs to the next round and stays.
    /// </summary>
    Task DeleteFrozenAsync(IReadOnlyCollection<LotteryEntry> entries);

    /// <summary>The current guesses for one number, oldest first (then by id).</summary>
    Task<List<LotteryGuess>> GetByNumberAsync(int number);

    /// <summary>How many current guesses each member has made, counted by the database.</summary>
    Task<Dictionary<ulong, int>> CountByDiscordIdAsync();
}