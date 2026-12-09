using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotteryResultRepository : IBaseRepository<LotteryResult>
{
    /// <summary>Every archived result, oldest first (then by id), sorted by the database.</summary>
    Task<List<LotteryResult>> GetOldestFirstAsync();
}