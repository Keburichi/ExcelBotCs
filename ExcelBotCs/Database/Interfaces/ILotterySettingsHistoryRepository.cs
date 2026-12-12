using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotterySettingsHistoryRepository : IBaseRepository<LotterySettingsHistory>, IIndexedRepository
{
    /// <summary>The newest audit row (highest version) for one settings key, or <c>null</c>.</summary>
    Task<LotterySettingsHistory?> GetLatestBySettingsKeyAsync(string settingsKey);
}
