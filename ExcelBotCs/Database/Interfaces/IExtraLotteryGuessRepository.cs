using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Database.Interfaces;

public interface IExtraLotteryGuessRepository : IBaseRepository<ExtraLotteryGuess>
{
    Task<List<ExtraLotteryGuess>> GetByDiscordIdAsync(ulong discordId);
    Task DeleteAllAsync();

    /// <summary>
    ///     Removes the extra guesses granted before <paramref name="cutoffUtc" />. A completed round passes its scheduled
    ///     time, so a grant made afterwards — for the next round — survives the cleanup.
    /// </summary>
    Task DeleteCreatedBeforeAsync(DateTime cutoffUtc);

    /// <summary>How many extra guesses each member was awarded, counted by the database.</summary>
    Task<Dictionary<ulong, int>> CountByDiscordIdAsync();
}