using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotteryEntryRepository : BaseRepository<LotteryEntry>, ILotteryEntryRepository
{
    public LotteryEntryRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_entries";
    }

    protected override IReadOnlyList<CreateIndexModel<LotteryEntry>> GetIndexModels()
    {
        return
        [
            Index("ux_lottery_entries_RoundKey_DiscordId_Number",
                Combine(Ascending(e => e.RoundKey), Ascending(e => e.DiscordId), Ascending(e => e.Number)),
                unique: true),
            Index("ix_lottery_entries_Number", Ascending(e => e.Number)),
            // The draw reads only the winning entries of a round, in the order they were recorded.
            Index("ix_lottery_entries_RoundKey_Number_DateCreated",
                Combine(Ascending(e => e.RoundKey), Ascending(e => e.Number), Ascending(e => e.DateCreated))),
            Index("ix_lottery_entries_DiscordId_RoundKey",
                Combine(Ascending(e => e.DiscordId), Ascending(e => e.RoundKey)))
        ];
    }

    public async Task<List<LotteryEntry>> GetByRoundKeyAndNumberAsync(LotteryRoundKey roundKey, int number)
    {
        return await Collection.Find(e => e.RoundKey == roundKey && e.Number == number)
            .SortBy(e => e.DateCreated)
            .ThenBy(e => e.Id)
            .ToListAsync();
    }

    public async Task<int> AddManyIfMissingAsync(IEnumerable<LotteryEntry> entries)
    {
        var now = DateTime.UtcNow;
        var writes = entries
            .Select(entry => (WriteModel<LotteryEntry>)new UpdateOneModel<LotteryEntry>(SameEntry(entry),
                InsertOnly(entry, now)) { IsUpsert = true })
            .ToList();

        if (writes.Count == 0) return 0;

        try
        {
            // Unordered: one round trip, and a duplicate does not stop the remaining upserts.
            var result = await Collection.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false });
            return result.Upserts.Count;
        }
        catch (MongoBulkWriteException<LotteryEntry> exception) when (MongoDuplicateKey.IsDuplicate(exception))
        {
            // Two concurrent upserts of the same entry: the unique index let exactly one of them insert.
            return exception.Result.Upserts.Count;
        }
    }

    public async Task<List<LotteryEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        return await Collection.Find(e => e.RoundKey == roundKey)
            .SortBy(e => e.Number)
            .ToListAsync();
    }

    public async Task<List<LotteryEntry>> GetByRoundKeyAndDiscordIdAsync(LotteryRoundKey roundKey, ulong discordId)
    {
        return await Collection.Find(e => e.RoundKey == roundKey && e.DiscordId == discordId)
            .SortBy(e => e.Number)
            .ToListAsync();
    }

    public async Task<List<LotteryEntry>> GetByDiscordIdAsync(ulong discordId)
    {
        return await Collection.Find(e => e.DiscordId == discordId)
            .SortBy(e => e.RoundKey)
            .ToListAsync();
    }

    public async Task<bool> AddIfMissingAsync(LotteryEntry entry)
    {
        // A concurrent copy of the same entry loses on the unique index (null): the other write already added it.
        var result = await UpsertIgnoringDuplicateAsync(SameEntry(entry), InsertOnly(entry, DateTime.UtcNow));
        return result?.UpsertedId != null;
    }

    private static FilterDefinition<LotteryEntry> SameEntry(LotteryEntry entry)
    {
        return Filter.Eq(e => e.RoundKey, entry.RoundKey) &
               Filter.Eq(e => e.DiscordId, entry.DiscordId) &
               Filter.Eq(e => e.Number, entry.Number);
    }

    /// <summary>
    ///     The fields an upserted entry is created with; an existing entry is left as it is. The copy of a live guess
    ///     keeps the instant the member made it, because the draw gives the rounding remainder to the winner whose
    ///     winning entry was recorded earliest. A caller without that information (the archive backfill) gets
    ///     <paramref name="now" />.
    /// </summary>
    private static UpdateDefinition<LotteryEntry> InsertOnly(LotteryEntry entry, DateTime now)
    {
        var createdAt = entry.DateCreated == default ? now : entry.DateCreated;

        return Update
            .SetOnInsert(e => e.RoundKey, entry.RoundKey)
            .SetOnInsert(e => e.DiscordId, entry.DiscordId)
            .SetOnInsert(e => e.Number, entry.Number)
            .SetOnInsert(e => e.DateCreated, createdAt)
            .SetOnInsert(e => e.DateModified, createdAt);
    }

    public async Task<long> DeleteByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        var result = await Collection.DeleteManyAsync(e => e.RoundKey == roundKey);
        return result.DeletedCount;
    }
}
