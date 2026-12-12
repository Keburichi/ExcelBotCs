using ExcelBotCs.Database;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.TestFramework.Database;
using ExcelBotCs.Tests.Utils;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using static ExcelBotCs.Tests.Utils.TestRoundKeys;

namespace ExcelBotCs.Tests.Database;

[Collection("MongoDB")]
public class LotterySettingsRepositoryTests : MongoDbTest
{
    private ILotterySettingsRepository _settings = null!;
    private ILotterySettingsHistoryRepository _history = null!;

    public LotterySettingsRepositoryTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _settings = new LotterySettingsRepository(mongoClient, databaseOptions);
        _history = new LotterySettingsHistoryRepository(mongoClient, databaseOptions);
    }

    [Fact]
    public async Task GetSingletonAsync_ReturnsNull_WhenNothingWasSavedYet()
    {
        var settings = await _settings.GetSingletonAsync();

        settings.ShouldBeNull();
    }

    [Fact]
    public async Task SaveAsync_CreatesTheSingletonDocument()
    {
        var updatedBy = ulong.Parse(GenerateRandomDiscordId());

        await _settings.SaveAsync(new LotterySettings
        {
            Values = new LotterySettingsValues("Tuesday", "20:00", "Europe/Berlin", "Monday", "20:00", "Europe/Berlin",
                true, false, "Win {winners}", "No win {number}"),
            Version = 1,
            UpdatedByDiscordId = updatedBy
        });

        var settings = await _settings.GetSingletonAsync();
        settings.ShouldNotBeNull();
        settings!.Key.ShouldBe("lottery");
        settings.Values.RunDay.ShouldBe("Tuesday");
        settings.Values.RunTime.ShouldBe("20:00");
        settings.Values.RunTimezone.ShouldBe("Europe/Berlin");
        settings.Values.ReminderDay.ShouldBe("Monday");
        settings.Values.ReminderTime.ShouldBe("20:00");
        settings.Values.ReminderTimezone.ShouldBe("Europe/Berlin");
        settings.Values.RemindersEnabled.ShouldBeTrue();
        settings.Values.PauseAutomation.ShouldBeFalse();
        settings.Values.WinTemplate.ShouldBe("Win {winners}");
        settings.Values.NoWinTemplate.ShouldBe("No win {number}");
        settings.Version.ShouldBe(1);
        settings.UpdatedByDiscordId.ShouldBe(updatedBy);
    }

    [Fact]
    public async Task SaveAsync_ReplacesTheSingleton_InsteadOfCreatingASecondOne()
    {
        await _settings.SaveAsync(Document("Tuesday", 1));

        await _settings.SaveAsync(Document("Wednesday", 2));

        var all = await _settings.GetAsync();
        all.Count.ShouldBe(1);
        all[0].Values.RunDay.ShouldBe("Wednesday");
        all[0].Version.ShouldBe(2);
    }

    [Fact]
    public async Task SettingsHistory_RecordsVersionsOldestFirst()
    {
        await _history.CreateAsync(new LotterySettingsHistory
        {
            SettingsKey = LotterySettings.SingletonKey,
            Version = 2,
            ActorDiscordId = ulong.Parse(GenerateRandomDiscordId()),
            ChangedAt = new DateTime(2026, 7, 21, 18, 0, 0, DateTimeKind.Utc),
            OldValues = new Dictionary<string, object?> { ["RunTime"] = "19:00" },
            NewValues = new Dictionary<string, object?> { ["RunTime"] = "20:00" }
        });
        await _history.CreateAsync(new LotterySettingsHistory
        {
            SettingsKey = LotterySettings.SingletonKey,
            Version = 1,
            ActorDiscordId = null,
            ChangedAt = new DateTime(2026, 7, 14, 18, 0, 0, DateTimeKind.Utc),
            OldValues = new Dictionary<string, object?>(),
            NewValues = new Dictionary<string, object?> { ["RunTime"] = "19:00" }
        });

        var history = await _history.GetBySettingsKeyAsync(LotterySettings.SingletonKey);

        history.Count.ShouldBe(2);
        history[0].Version.ShouldBe(1);
        history[1].Version.ShouldBe(2);
        history[1].OldValues["RunTime"].ShouldBe("19:00");
        history[1].NewValues["RunTime"].ShouldBe("20:00");
        history[1].ActorDiscordId.ShouldNotBeNull();
        history[0].ActorDiscordId.ShouldBeNull();
    }

    [Fact]
    public async Task TrySaveAsync_RejectsAStaleVersion_AndKeepsTheDryRunMarker()
    {
        await _settings.EnsureIndexesAsync();

        // The dry-run tick created the singleton before any admin save; it has no Version yet.
        await _settings.SetLastDryRunRoundKeyAsync(Key("2026-03-10"));

        (await _settings.TrySaveAsync(Document("Tuesday", 1), 0)).ShouldBeTrue();

        // A second admin who also read version 0 loses the race instead of overwriting version 1.
        (await _settings.TrySaveAsync(Document("Friday", 1), 0)).ShouldBeFalse();

        (await _settings.TrySaveAsync(Document("Wednesday", 2), 1)).ShouldBeTrue();

        var stored = await _settings.GetSingletonAsync();
        stored!.Values.RunDay.ShouldBe("Wednesday");
        stored.Version.ShouldBe(2);
        stored.LastDryRunRoundKey.ShouldBe(Key("2026-03-10"));
        (await _settings.GetAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task TrySaveAsync_CreatesTheSingleton_OnAFirstSave()
    {
        await _settings.EnsureIndexesAsync();

        (await _settings.TrySaveAsync(Document("Tuesday", 1), 0)).ShouldBeTrue();
        (await _settings.TrySaveAsync(Document("Friday", 1), 0)).ShouldBeFalse();

        var stored = await _settings.GetSingletonAsync();
        stored!.Key.ShouldBe(LotterySettings.SingletonKey);
        stored.Values.RunDay.ShouldBe("Tuesday");
    }

    private static LotterySettings Document(string runDay, int version)
    {
        return new LotterySettings
        {
            Values = LotterySettingsValues.Defaults with { RunDay = runDay },
            Version = version
        };
    }
}
