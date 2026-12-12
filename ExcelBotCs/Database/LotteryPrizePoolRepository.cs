using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotteryPrizePoolRepository : BaseRepository<LotteryPrize>, ILotteryPrizePoolRepository
{
    public LotteryPrizePoolRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_prize_pool";
    }

    protected override IReadOnlyList<CreateIndexModel<LotteryPrize>> GetIndexModels()
    {
        return
        [
            // The in-pool queue, in the order the items were added.
            Index("ix_lottery_prize_pool_Status_AddedAt_Id",
                Combine(Ascending(p => p.Status), Ascending(p => p.AddedAt), Ascending(p => p.Id))),
            Index("ix_lottery_prize_pool_AwardedRoundKey", Ascending(p => p.AwardedRoundKey))
        ];
    }

    /// <summary><c>ix_lottery_prize_pool_Status</c> is a prefix of <c>ix_lottery_prize_pool_Status_AddedAt_Id</c>.</summary>
    protected override IReadOnlyList<string> GetObsoleteIndexNames()
    {
        return ["ix_lottery_prize_pool_Status"];
    }

    public async Task<int> CountInPoolAsync()
    {
        return (int)await Collection.CountDocumentsAsync(p => p.Status == LotteryPrizePoolStatus.InPool);
    }

    public Task<LotteryPrize?> TryAwardAsync(string prizeId, ulong winnerDiscordId, string winnerName,
        LotteryRoundKey roundKey, ulong? actorDiscordId, DateTime awardedAtUtc)
    {
        // Claim the item only while it is still in the pool: two admins assigning it at once cannot both win.
        return TryUpdateAndGetAsync(
            Filter.Eq(p => p.Id, prizeId) & Filter.Eq(p => p.Status, LotteryPrizePoolStatus.InPool),
            Update
                .Set(p => p.Status, LotteryPrizePoolStatus.Awarded)
                .Set(p => p.AwardedToDiscordId, winnerDiscordId)
                .Set(p => p.AwardedToName, winnerName)
                .Set(p => p.AwardedRoundKey, roundKey)
                .Set(p => p.AwardedByDiscordId, actorDiscordId)
                .Set(p => p.AwardedAt, awardedAtUtc)
                .Set(p => p.DateModified, DateTime.UtcNow));
    }

    public async Task<long> ReturnToPoolAsync(IEnumerable<string> prizeIds, ulong awardedToDiscordId)
    {
        var filter = Filter.In(p => p.Id, prizeIds) &
                     Filter.Eq(p => p.Status, LotteryPrizePoolStatus.Awarded) &
                     Filter.Eq(p => p.AwardedToDiscordId, awardedToDiscordId);

        var update = Update
            .Set(p => p.Status, LotteryPrizePoolStatus.InPool)
            .Set(p => p.AwardedToDiscordId, null)
            .Set(p => p.AwardedToName, null)
            .Set(p => p.AwardedRoundKey, null)
            .Set(p => p.AwardedByDiscordId, null)
            .Set(p => p.AwardedAt, null)
            .Set(p => p.DateModified, DateTime.UtcNow);

        var result = await Collection.UpdateManyAsync(filter, update);
        return result.ModifiedCount;
    }

    public async Task<bool> TryDeleteInPoolAsync(string prizeId)
    {
        var result = await Collection.DeleteOneAsync(p =>
            p.Id == prizeId && p.Status == LotteryPrizePoolStatus.InPool);
        return result.DeletedCount > 0;
    }

    public async Task<List<LotteryPrize>> GetInPoolAsync()
    {
        return await Collection.Find(p => p.Status == LotteryPrizePoolStatus.InPool)
            .SortBy(p => p.AddedAt)
            .ThenBy(p => p.Id)
            .ToListAsync();
    }

    public async Task<List<LotteryPrize>> GetByAwardedRoundKeyAsync(LotteryRoundKey roundKey)
    {
        return await Collection.Find(p => p.AwardedRoundKey == roundKey)
            .SortBy(p => p.Name)
            .ToListAsync();
    }
}
