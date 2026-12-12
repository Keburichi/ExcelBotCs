using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

public interface ILotteryAwardRepository : IBaseRepository<LotteryAward>, IIndexedRepository
{
    Task<List<LotteryAward>> GetByRoundKeyAsync(LotteryRoundKey roundKey);
    Task<List<LotteryAward>> GetByRoundKeyAndDiscordIdAsync(LotteryRoundKey roundKey, ulong discordId);
    Task<List<LotteryAward>> GetByDiscordIdAsync(ulong discordId);
}
