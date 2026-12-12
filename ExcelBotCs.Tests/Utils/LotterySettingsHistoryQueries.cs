using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Tests.Utils;

public static class LotterySettingsHistoryQueries
{
    /// <summary>The audit rows for one settings key, oldest version first.</summary>
    public static async Task<List<LotterySettingsHistory>> GetBySettingsKeyAsync(
        this ILotterySettingsHistoryRepository repository, string settingsKey)
    {
        return (await repository.GetAsync())
            .Where(row => row.SettingsKey == settingsKey)
            .OrderBy(row => row.Version)
            .ToList();
    }
}
