using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotteryWinnerRepository : BaseRepository<LotteryWinner>, ILotteryWinnerRepository
{
    public LotteryWinnerRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_winners";
    }

    /// <summary>
    ///     The timeline order: newest round first, then creation order and finally the id within the round. The id makes
    ///     the order total, so the keyset filter can resume in the middle of a shared draw without losing or repeating a
    ///     row.
    /// </summary>
    private static readonly SortDefinition<LotteryWinner> TimelineOrder = Builders<LotteryWinner>.Sort
        .Descending(w => w.RoundKey)
        .Ascending(w => w.DateCreated)
        .Ascending(w => w.Id);

    protected override IReadOnlyList<CreateIndexModel<LotteryWinner>> GetIndexModels()
    {
        // No unique index: historical rows share a round with DiscordId null and a shared draw has two winners.
        return
        [
            // The timeline order. It also serves every RoundKey equality read, which is why the single-field RoundKey
            // index is obsolete.
            Index("ix_lottery_winners_RoundKey_DateCreated_Id",
                Combine(Descending(w => w.RoundKey), Ascending(w => w.DateCreated), Ascending(w => w.Id))),
            // The payouts table filtered by status in the same order, and the pending-count badge.
            Index("ix_lottery_winners_PayoutStatus_RoundKey_DateCreated_Id",
                Combine(Ascending(w => w.PayoutStatus), Descending(w => w.RoundKey), Ascending(w => w.DateCreated),
                    Ascending(w => w.Id))),
            Index("ix_lottery_winners_DiscordId", Ascending(w => w.DiscordId)),
            Index("ix_lottery_winners_Guess", Ascending(w => w.Guess))
        ];
    }

    /// <summary><c>ix_lottery_winners_RoundKey</c> is a prefix of <c>ix_lottery_winners_RoundKey_DateCreated_Id</c>.</summary>
    protected override IReadOnlyList<string> GetObsoleteIndexNames()
    {
        return ["ix_lottery_winners_RoundKey"];
    }

    public async Task<List<LotteryWinner>> GetByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        return await Collection.Find(w => w.RoundKey == roundKey)
            .SortBy(w => w.DateCreated)
            .ToListAsync();
    }

    public async Task<List<LotteryWinner>> GetLatestAsync(int limit)
    {
        return await Collection.Find(_ => true)
            .SortByDescending(w => w.RoundKey)
            .ThenBy(w => w.DateCreated)
            .Limit(limit)
            .ToListAsync();
    }

    public Task<List<LotteryWinner>> GetHistoryPageAsync(LotteryWinnerPageAnchor? after, int limit)
    {
        return GetPayoutPageAsync(null, after, limit);
    }

    public async Task<List<LotteryWinner>> GetPayoutPageAsync(LotteryPayoutStatus? payoutStatus,
        LotteryWinnerPageAnchor? after, int limit)
    {
        var filter = Filter.Empty;
        if (payoutStatus is not null) filter &= Filter.Eq(w => w.PayoutStatus, payoutStatus.Value);
        if (after is not null) filter &= StrictlyAfter(after);

        return await Collection.Find(filter).Sort(TimelineOrder).Limit(limit).ToListAsync();
    }

    public async Task<LotteryWinnerHistoryCounts> GetHistoryCountsAsync()
    {
        // One aggregation instead of pulling every distinct round key to the client: group per round, then fold the
        // rounds into the totals. $max on a string is a binary comparison, which is the ordinal order of RoundKey.
        var totals = await Collection.Aggregate()
            .Group(w => w.RoundKey, round => new { RoundKey = round.Key, Winners = round.Count() })
            .Group(_ => 1, rounds => new
            {
                Winners = rounds.Sum(round => round.Winners),
                Draws = rounds.Count(),
                Newest = rounds.Max(round => round.RoundKey)
            })
            .FirstOrDefaultAsync();

        return totals is null
            ? new LotteryWinnerHistoryCounts(0, 0, null)
            : new LotteryWinnerHistoryCounts(totals.Winners, totals.Draws, totals.Newest);
    }

    public async Task<bool> AddIfMissingAsync(LotteryWinner winner)
    {
        // Winners have no unique index (historical rows share a round with a null DiscordId and a shared draw has
        // several rows), so the natural key is matched explicitly. A retried draw resumes instead of paying twice.
        var filter = Filter.Eq(w => w.RoundKey, winner.RoundKey) &
                     Filter.Eq(w => w.DiscordId, winner.DiscordId) &
                     Filter.Eq(w => w.Guess, winner.Guess);

        var createdAt = winner.DateCreated == default ? DateTime.UtcNow : winner.DateCreated;

        var update = Update
            .SetOnInsert(w => w.RoundKey, winner.RoundKey)
            .SetOnInsert(w => w.DiscordId, winner.DiscordId)
            .SetOnInsert(w => w.DisplayName, winner.DisplayName)
            .SetOnInsert(w => w.Guess, winner.Guess)
            .SetOnInsert(w => w.GilPrize, winner.GilPrize)
            .SetOnInsert(w => w.BonusItems, winner.BonusItems)
            .SetOnInsert(w => w.PayoutStatus, winner.PayoutStatus)
            .SetOnInsert(w => w.DateCreated, createdAt)
            .SetOnInsert(w => w.DateModified, createdAt);

        var result = await Collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true });
        return result.UpsertedId != null;
    }

    public async Task<int> CountByPayoutStatusAsync(LotteryPayoutStatus payoutStatus)
    {
        return (int)await Collection.CountDocumentsAsync(w => w.PayoutStatus == payoutStatus);
    }

    public async Task<long> DeleteByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        var result = await Collection.DeleteManyAsync(w => w.RoundKey == roundKey);
        return result.DeletedCount;
    }

    public Task<LotteryWinner?> TrySetPayoutAsync(string id, LotteryRoundKey roundKey, LotteryPayoutStatus expectedStatus,
        LotteryPayoutStatus newStatus, ulong actorDiscordId, DateTime atUtc, string? note,
        IReadOnlyCollection<string> removeBonusItems)
    {
        // Compare-and-set on the current status: two admins settling the same payout cannot both apply a transition,
        // and the BonusItems array is changed in place instead of being replaced by a stale copy.
        var update = Update
            .Set(w => w.PayoutStatus, newStatus)
            .Set(w => w.PayoutActorDiscordId, actorDiscordId)
            .Set(w => w.PayoutAt, atUtc)
            .Set(w => w.PayoutNote, note)
            .Set(w => w.DateModified, atUtc);

        if (removeBonusItems.Count > 0) update = update.PullAll(w => w.BonusItems, removeBonusItems);

        return TryUpdateAndGetAsync(ById(id, roundKey) & Filter.Eq(w => w.PayoutStatus, expectedStatus), update);
    }

    public Task<LotteryWinner?> TryAddPrizeItemAsync(string id, LotteryRoundKey roundKey, string prizeItem)
    {
        // A forfeited winner cannot receive an item; checking it in the filter closes the gap between the caller's read
        // and this write.
        return TryUpdateAndGetAsync(
            ById(id, roundKey) & Filter.Ne(w => w.PayoutStatus, LotteryPayoutStatus.Forfeited),
            Update.AddToSet(w => w.BonusItems, prizeItem).Set(w => w.DateModified, DateTime.UtcNow));
    }

    public async Task<long> RemovePrizeItemsAsync(LotteryRoundKey roundKey, IReadOnlyCollection<string> prizeItems)
    {
        if (prizeItems.Count == 0) return 0;

        var result = await Collection.UpdateManyAsync(
            Filter.Eq(w => w.RoundKey, roundKey),
            Update.PullAll(w => w.BonusItems, prizeItems).Set(w => w.DateModified, DateTime.UtcNow));
        return result.ModifiedCount;
    }

    private static FilterDefinition<LotteryWinner> ById(string id, LotteryRoundKey roundKey)
    {
        return Filter.Eq(w => w.Id, id) & Filter.Eq(w => w.RoundKey, roundKey);
    }

    /// <summary>The keyset filter that agrees with <see cref="TimelineOrder" />: rows strictly after the anchor.</summary>
    private static FilterDefinition<LotteryWinner> StrictlyAfter(LotteryWinnerPageAnchor after)
    {
        var laterInTheRound = Filter.Gt(w => w.DateCreated, after.DateCreatedUtc) |
                              (Filter.Eq(w => w.DateCreated, after.DateCreatedUtc) & Filter.Gt(w => w.Id, after.Id));

        return Filter.Lt(w => w.RoundKey, after.RoundKey) |
               (Filter.Eq(w => w.RoundKey, after.RoundKey) & laterInTheRound);
    }
}
