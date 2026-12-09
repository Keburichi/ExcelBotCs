using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Database.Interfaces;

public interface IExtraLotteryGuessRepository : IBaseRepository<ExtraLotteryGuess>
{
    Task<List<ExtraLotteryGuess>> GetByDiscordIdAsync(ulong discordId);
    Task DeleteAllAsync();

    /// <summary>How many extra guesses each member was awarded, counted by the database.</summary>
    Task<Dictionary<ulong, int>> CountByDiscordIdAsync();
}