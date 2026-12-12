using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotterySettingsRepository : BaseRepository<LotterySettings>, ILotterySettingsRepository
{
    public LotterySettingsRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_settings";
    }

    protected override IReadOnlyList<CreateIndexModel<LotterySettings>> GetIndexModels()
    {
        return
        [
            Index("ux_lottery_settings_Key", Ascending(s => s.Key), unique: true)
        ];
    }

    public async Task<LotterySettings?> GetSingletonAsync()
    {
        return await Collection.Find(s => s.Key == LotterySettings.SingletonKey).FirstOrDefaultAsync();
    }

    public async Task SaveAsync(LotterySettings settings)
    {
        settings.Key = LotterySettings.SingletonKey;

        var existing = await GetSingletonAsync();
        if (existing is null)
        {
            await CreateAsync(settings);
            return;
        }

        // Keep the stored document identity: a replaced document must not try to change _id or DateCreated.
        settings.Id = existing.Id;
        settings.DateCreated = existing.DateCreated;
        await UpdateAsync(settings.Id, settings);
    }

    public async Task<bool> TrySaveAsync(LotterySettings settings, int expectedVersion)
    {
        var versionMatches = Filter.Eq(s => s.Version, expectedVersion);

        // A singleton created by the dry-run marker never had a Version written; it counts as version 0.
        if (expectedVersion == 0) versionMatches |= Filter.Exists(s => s.Version, false);

        var filter = Filter.Eq(s => s.Key, LotterySettings.SingletonKey) & versionMatches;

        var now = DateTime.UtcNow;

        // $set of the values subdocument rather than a whole-document replace, so a concurrent dry-run marker write is
        // never overwritten by a stale copy.
        var update = Update
            .Set(s => s.Values, settings.Values)
            .Set(s => s.Version, settings.Version)
            .Set(s => s.UpdatedByDiscordId, settings.UpdatedByDiscordId)
            .Set(s => s.DateModified, now)
            .SetOnInsert(s => s.Key, LotterySettings.SingletonKey)
            .SetOnInsert(s => s.DateCreated, now);

        // A lost race (null): the document exists at another version, so the upsert tried a second singleton and the
        // unique Key index refused it.
        var result = await UpsertIgnoringDuplicateAsync(filter, update);
        return result is not null && (result.MatchedCount > 0 || result.UpsertedId is not null);
    }

    public async Task SetLastDryRunRoundKeyAsync(LotteryRoundKey roundKey)
    {
        var now = DateTime.UtcNow;

        // The document may not exist yet (a dry-run week before the first admin save), so the insert carries the §7
        // defaults: a bare document with empty fields would make the settings look corrupt and degrade the startup check.
        var update = Update
            .Set(s => s.LastDryRunRoundKey, roundKey)
            .Set(s => s.DateModified, now)
            .SetOnInsert(s => s.Key, LotterySettings.SingletonKey)
            .SetOnInsert(s => s.Values, LotterySettingsValues.Defaults)
            .SetOnInsert(s => s.DateCreated, now);

        // Two ticks may race to create the singleton; the row that wins carries the same marker value.
        await UpsertIgnoringDuplicateAsync(Filter.Eq(s => s.Key, LotterySettings.SingletonKey), update);
    }
}
