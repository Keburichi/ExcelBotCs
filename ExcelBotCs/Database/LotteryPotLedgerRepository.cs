using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotteryPotLedgerRepository : BaseRepository<LotteryPotLedgerEntry>, ILotteryPotLedgerRepository
{
    public LotteryPotLedgerRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_pot_ledger";
    }

    /// <summary>Contention on the pot is a handful of admins and one scheduler; this bound is never reached in practice.</summary>
    private const int MaxAppendAttempts = 20;

    protected override IReadOnlyList<CreateIndexModel<LotteryPotLedgerEntry>> GetIndexModels()
    {
        return
        [
            Index("ix_lottery_pot_ledger_RoundKey_DateCreated",
                Combine(Ascending(e => e.RoundKey), Descending(e => e.DateCreated))),
            Index("ix_lottery_pot_ledger_Type", Ascending(e => e.Type)),
            Index("ux_lottery_pot_ledger_IdempotencyKey", Ascending(e => e.IdempotencyKey), unique: true),
            // The admin ledger table and GetLatestAsync: newest first by creation instant, id as the tie-breaker.
            Index("ix_lottery_pot_ledger_DateCreated_Id",
                Combine(Descending(e => e.DateCreated), Descending(e => e.Id))),
            // The chain head (the current pot) and the optimistic-concurrency guard of AppendChainedAsync. Partial,
            // because the hand-inserted opening balance and older entries carry no sequence.
            PartialUniqueIndex("ux_lottery_pot_ledger_Sequence", Descending(e => e.Sequence),
                Filter.Type(e => e.Sequence, BsonType.Int64))
        ];
    }

    public async Task<LotteryPotLedgerEntry?> GetHeadAsync()
    {
        // A sequenced entry is always newer than an unsequenced one (the sequence started after them), so the highest
        // sequence wins; without any, the newest unsequenced entry is the head.
        var sequenced = await Collection
            .Find(Filter.Type(e => e.Sequence, BsonType.Int64))
            .SortByDescending(e => e.Sequence)
            .FirstOrDefaultAsync();

        return sequenced ?? (await GetLatestAsync(1)).FirstOrDefault();
    }

    public async Task<LotteryPotLedgerEntry> AppendChainedAsync(LotteryPotLedgerEntry entry,
        Action<LotteryPotLedgerEntry, long> applyBalance, long emptyLedgerBalance)
    {
        for (var attempt = 1;; attempt++)
        {
            var stored = await GetByIdempotencyKeyAsync(entry.IdempotencyKey);
            if (stored is not null) return stored;

            var head = await GetHeadAsync();
            var balance = head?.BalanceAfter ?? emptyLedgerBalance;
            applyBalance(entry, balance);

            entry.Id = ObjectId.GenerateNewId().ToString();
            entry.Sequence = (head?.Sequence ?? 0) + 1;

            try
            {
                await CreateAsync(entry);
                return entry;
            }
            catch (MongoWriteException exception) when (MongoDuplicateKey.IsDuplicate(exception) &&
                                                        attempt < MaxAppendAttempts)
            {
                // Either the idempotency key was written concurrently (the next loop returns that entry) or another
                // writer took this sequence, so the head moved: read it again and recompute the balance from it.
            }
        }
    }

    public async Task<List<LotteryPotLedgerEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        return await Collection.Find(e => e.RoundKey == roundKey)
            .SortBy(e => e.DateCreated)
            .ThenBy(e => e.Id)
            .ToListAsync();
    }

    public async Task<List<LotteryPotLedgerEntry>> GetLatestAsync(int limit)
    {
        return await Collection.Find(_ => true)
            .SortByDescending(e => e.DateCreated)
            .ThenByDescending(e => e.Id)
            .Limit(limit)
            .ToListAsync();
    }

    public async Task<LotteryPotLedgerEntry?> GetByIdempotencyKeyAsync(string idempotencyKey)
    {
        return await Collection.Find(e => e.IdempotencyKey == idempotencyKey).FirstOrDefaultAsync();
    }

    public async Task<List<LotteryPotLedgerEntry>> GetPageAsync(LotteryLedgerPageAnchor? after, int limit)
    {
        var sort = Builders<LotteryPotLedgerEntry>.Sort
            .Descending(e => e.DateCreated)
            .Descending(e => e.Id);

        var filter = Filter.Empty;
        if (after is not null)
        {
            filter = Filter.Or(
                Filter.Lt(e => e.DateCreated, after.DateCreatedUtc),
                Filter.And(
                    Filter.Eq(e => e.DateCreated, after.DateCreatedUtc),
                    Filter.Lt(e => e.Id, after.Id)));
        }

        return await Collection.Find(filter).Sort(sort).Limit(limit).ToListAsync();
    }
}
