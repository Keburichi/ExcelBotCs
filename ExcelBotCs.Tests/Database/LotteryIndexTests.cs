using ExcelBotCs.Database;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.TestFramework.Database;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ExcelBotCs.Tests.Database;

/// <summary>
///     The lottery indexes are part of the data contract of spec §6: they make <c>RoundKey</c> unique, make
///     ledger retries idempotent, and keep the number statistics cheap. Later tickets (scheduler, history,
///     announcements) rely on these exact names, so the tests pin them.
/// </summary>
[Collection("MongoDB")]
public class LotteryIndexTests : MongoDbTest
{
    private IMongoClient _mongoClient = null!;
    private ILotteryRoundRepository _rounds = null!;
    private ILotteryEntryRepository _entries = null!;
    private ILotteryWinnerRepository _winners = null!;
    private ILotteryPotLedgerRepository _ledger = null!;
    private ILotteryReminderOptinRepository _optins = null!;
    private ILotteryAwardRepository _awards = null!;
    private ILotteryPrizePoolRepository _prizes = null!;
    private ILotterySettingsRepository _settings = null!;
    private ILotterySettingsHistoryRepository _settingsHistory = null!;

    public LotteryIndexTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _mongoClient = mongoClient;
        _rounds = new LotteryRoundRepository(mongoClient, databaseOptions);
        _entries = new LotteryEntryRepository(mongoClient, databaseOptions);
        _winners = new LotteryWinnerRepository(mongoClient, databaseOptions);
        _ledger = new LotteryPotLedgerRepository(mongoClient, databaseOptions);
        _optins = new LotteryReminderOptinRepository(mongoClient, databaseOptions);
        _awards = new LotteryAwardRepository(mongoClient, databaseOptions);
        _prizes = new LotteryPrizePoolRepository(mongoClient, databaseOptions);
        _settings = new LotterySettingsRepository(mongoClient, databaseOptions);
        _settingsHistory = new LotterySettingsHistoryRepository(mongoClient, databaseOptions);
    }

    [Fact]
    public async Task EnsureIndexesAsync_CreatesAllSpecIndexes()
    {
        await EnsureAllIndexesAsync();

        var rounds = await ReadIndexesAsync("lottery_rounds");
        rounds["ux_lottery_rounds_RoundKey"].Unique.ShouldBeTrue();
        rounds["ux_lottery_rounds_RoundKey"].Keys.ShouldBe(["RoundKey"]);
        rounds["ix_lottery_rounds_ScheduledAt"].Unique.ShouldBeFalse();
        rounds["ix_lottery_rounds_ScheduledAt"].Keys.ShouldBe(["ScheduledAt"]);
        rounds["ix_lottery_rounds_Status_ScheduledAt"].Keys.ShouldBe(["Status", "ScheduledAt"]);
        rounds["ix_lottery_rounds_Status_ScheduledAt"].Directions.ShouldBe(["1", "-1"]);
        rounds.ShouldNotContainKey("ix_lottery_rounds_Status");

        var entries = await ReadIndexesAsync("lottery_entries");
        entries["ux_lottery_entries_RoundKey_DiscordId_Number"].Unique.ShouldBeTrue();
        entries["ux_lottery_entries_RoundKey_DiscordId_Number"].Keys
            .ShouldBe(["RoundKey", "DiscordId", "Number"]);
        entries["ix_lottery_entries_Number"].Unique.ShouldBeFalse();
        entries["ix_lottery_entries_Number"].Keys.ShouldBe(["Number"]);
        entries["ix_lottery_entries_RoundKey_Number_DateCreated"].Keys.ShouldBe(["RoundKey", "Number", "DateCreated"]);
        entries["ix_lottery_entries_DiscordId_RoundKey"].Keys.ShouldBe(["DiscordId", "RoundKey"]);

        var winners = await ReadIndexesAsync("lottery_winners");
        winners["ix_lottery_winners_RoundKey_DateCreated_Id"].Keys.ShouldBe(["RoundKey", "DateCreated", "_id"]);
        winners["ix_lottery_winners_RoundKey_DateCreated_Id"].Directions.ShouldBe(["-1", "1", "1"]);
        winners["ix_lottery_winners_PayoutStatus_RoundKey_DateCreated_Id"].Keys
            .ShouldBe(["PayoutStatus", "RoundKey", "DateCreated", "_id"]);
        winners.ShouldNotContainKey("ix_lottery_winners_RoundKey");
        winners["ix_lottery_winners_DiscordId"].Keys.ShouldBe(["DiscordId"]);
        winners["ix_lottery_winners_Guess"].Keys.ShouldBe(["Guess"]);
        winners.Values.ShouldAllBe(i => !i.Unique);

        var ledger = await ReadIndexesAsync("lottery_pot_ledger");
        ledger["ux_lottery_pot_ledger_IdempotencyKey"].Unique.ShouldBeTrue();
        ledger["ux_lottery_pot_ledger_IdempotencyKey"].Keys.ShouldBe(["IdempotencyKey"]);
        ledger["ix_lottery_pot_ledger_RoundKey_DateCreated"].Keys.ShouldBe(["RoundKey", "DateCreated"]);
        ledger["ix_lottery_pot_ledger_RoundKey_DateCreated"].Directions.ShouldBe(["1", "-1"]);
        ledger["ix_lottery_pot_ledger_Type"].Keys.ShouldBe(["Type"]);
        ledger["ix_lottery_pot_ledger_DateCreated_Id"].Keys.ShouldBe(["DateCreated", "_id"]);
        ledger["ux_lottery_pot_ledger_Sequence"].Unique.ShouldBeTrue();
        ledger["ux_lottery_pot_ledger_Sequence"].Keys.ShouldBe(["Sequence"]);

        var optins = await ReadIndexesAsync("lottery_reminder_optins");
        optins["ux_lottery_reminder_optins_DiscordId"].Unique.ShouldBeTrue();
        optins["ux_lottery_reminder_optins_DiscordId"].Keys.ShouldBe(["DiscordId"]);

        var awards = await ReadIndexesAsync("lottery_awards");
        awards["ix_lottery_awards_RoundKey_DiscordId"].Keys.ShouldBe(["RoundKey", "DiscordId"]);
        awards["ix_lottery_awards_DiscordId_RoundKey"].Keys.ShouldBe(["DiscordId", "RoundKey"]);

        var prizes = await ReadIndexesAsync("lottery_prize_pool");
        prizes["ix_lottery_prize_pool_Status_AddedAt_Id"].Keys.ShouldBe(["Status", "AddedAt", "_id"]);
        prizes.ShouldNotContainKey("ix_lottery_prize_pool_Status");
        prizes["ix_lottery_prize_pool_AwardedRoundKey"].Keys.ShouldBe(["AwardedRoundKey"]);

        var settings = await ReadIndexesAsync("lottery_settings");
        settings["ux_lottery_settings_Key"].Unique.ShouldBeTrue();
        settings["ux_lottery_settings_Key"].Keys.ShouldBe(["Key"]);

        var settingsHistory = await ReadIndexesAsync("lottery_settings_history");
        settingsHistory["ix_lottery_settings_history_SettingsKey_Version"].Keys
            .ShouldBe(["SettingsKey", "Version"]);
    }

    [Fact]
    public async Task EnsureIndexesAsync_IsIdempotent()
    {
        await EnsureAllIndexesAsync();
        var before = (await ReadIndexesAsync("lottery_rounds")).Keys.Count;

        await EnsureAllIndexesAsync();

        var after = await ReadIndexesAsync("lottery_rounds");
        after.Keys.Count.ShouldBe(before);
    }

    [Fact]
    public async Task EnsureIndexesAsync_DropsTheSingleFieldIndexesACompoundIndexReplaced()
    {
        // A database migrated by the earlier index set still carries the single-field indexes.
        var database = _mongoClient.GetDatabase("TestDatabase");
        await database.GetCollection<BsonDocument>("lottery_rounds").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("Status", 1),
                new CreateIndexOptions { Name = "ix_lottery_rounds_Status" }));
        await database.GetCollection<BsonDocument>("lottery_winners").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("RoundKey", 1),
                new CreateIndexOptions { Name = "ix_lottery_winners_RoundKey" }));

        await EnsureAllIndexesAsync();

        (await ReadIndexesAsync("lottery_rounds")).ShouldNotContainKey("ix_lottery_rounds_Status");
        (await ReadIndexesAsync("lottery_winners")).ShouldNotContainKey("ix_lottery_winners_RoundKey");
        (await ReadIndexesAsync("lottery_rounds")).ShouldContainKey("ix_lottery_rounds_Status_ScheduledAt");
    }

    [Fact]
    public async Task SequenceIndex_AllowsManyUnsequencedEntries_ButRejectsADuplicateSequence()
    {
        await EnsureAllIndexesAsync();

        // The hand-inserted opening balance and older entries carry no Sequence; the partial index ignores them.
        await _ledger.CreateAsync(new LotteryPotLedgerEntry { IdempotencyKey = "a", Type = LotteryPotLedgerType.Correction });
        await _ledger.CreateAsync(new LotteryPotLedgerEntry { IdempotencyKey = "b", Type = LotteryPotLedgerType.Correction });

        await _ledger.CreateAsync(new LotteryPotLedgerEntry { IdempotencyKey = "c", Sequence = 1 });
        var duplicate = await Should.ThrowAsync<MongoWriteException>(() =>
            _ledger.CreateAsync(new LotteryPotLedgerEntry { IdempotencyKey = "d", Sequence = 1 }));
        MongoDuplicateKey.IsDuplicate(duplicate).ShouldBeTrue();
    }

    private async Task EnsureAllIndexesAsync()
    {
        await _rounds.EnsureIndexesAsync();
        await _entries.EnsureIndexesAsync();
        await _winners.EnsureIndexesAsync();
        await _ledger.EnsureIndexesAsync();
        await _optins.EnsureIndexesAsync();
        await _awards.EnsureIndexesAsync();
        await _prizes.EnsureIndexesAsync();
        await _settings.EnsureIndexesAsync();
        await _settingsHistory.EnsureIndexesAsync();
    }

    private async Task<Dictionary<string, IndexInfo>> ReadIndexesAsync(string collectionName)
    {
        var database = _mongoClient.GetDatabase("TestDatabase");
        var cursor = await database.GetCollection<BsonDocument>(collectionName).Indexes.ListAsync();
        var documents = await cursor.ToListAsync();

        return documents.ToDictionary(
            d => d["name"].AsString,
            d => new IndexInfo(
                d["key"].AsBsonDocument.Names.ToList(),
                d["key"].AsBsonDocument.Elements.Select(e => e.Value.ToString()!).ToList(),
                d.TryGetValue("unique", out var unique) && unique.ToBoolean()));
    }

    private sealed record IndexInfo(List<string> Keys, List<string> Directions, bool Unique);
}
