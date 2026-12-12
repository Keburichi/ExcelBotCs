using ExcelBotCs.Database;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.TestFramework.Database;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using static ExcelBotCs.Tests.Utils.TestRoundKeys;

namespace ExcelBotCs.Tests.Database;

[Collection("MongoDB")]
public class LotteryWinnerRepositoryTests : MongoDbTest
{
    private ILotteryWinnerRepository _repository = null!;

    public LotteryWinnerRepositoryTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _repository = new LotteryWinnerRepository(mongoClient, databaseOptions);
    }

    [Fact]
    public async Task GetByRoundKeyAsync_ReturnsWinnersOfThatRoundNewestFirstWithinTheRound()
    {
        var discordId = ulong.Parse(GenerateRandomDiscordId());
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-07-21"),
            DiscordId = discordId,
            DisplayName = "Siegward",
            Guess = 56,
            GilPrize = 80000000,
            BonusItems = ["Chaotic Mount"],
            PayoutStatus = LotteryPayoutStatus.Paid
        });

        var winners = await _repository.GetByRoundKeyAsync(Key("2026-07-21"));

        winners.Count.ShouldBe(1);
        winners[0].RoundKey.ShouldBe(Key("2026-07-21"));
        winners[0].DiscordId.ShouldBe(discordId);
        winners[0].DisplayName.ShouldBe("Siegward");
        winners[0].Guess.ShouldBe(56);
        winners[0].GilPrize.ShouldBe(80000000);
        winners[0].BonusItems.ShouldBe(new[] { "Chaotic Mount" });
        winners[0].PayoutStatus.ShouldBe(LotteryPayoutStatus.Paid);
    }

    [Fact]
    public async Task CreateAsync_PersistsHistoricalWinnerWithoutDiscordId()
    {
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-01-01"),
            DiscordId = null,
            DisplayName = "Karya",
            Guess = 66,
            GilPrize = 2500000,
            BonusItems = [],
            PayoutStatus = LotteryPayoutStatus.Paid,
            PayoutNote = "historical record"
        });

        var winners = await _repository.GetByRoundKeyAsync(Key("2026-01-01"));

        winners.Count.ShouldBe(1);
        winners[0].DiscordId.ShouldBeNull();
        winners[0].BonusItems.ShouldBeEmpty();
        winners[0].PayoutActorDiscordId.ShouldBeNull();
        winners[0].PayoutAt.ShouldBeNull();
        winners[0].PayoutNote.ShouldBe("historical record");
    }

    [Fact]
    public async Task CreateAsync_AllowsTwoHistoricalWinnersInTheSameRound()
    {
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-01-01"), DiscordId = null, DisplayName = "Karya", Guess = 66, GilPrize = 2500000,
            BonusItems = [], PayoutStatus = LotteryPayoutStatus.Paid
        });
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-01-01"), DiscordId = null, DisplayName = "Uma", Guess = 66, GilPrize = 2500000,
            BonusItems = [], PayoutStatus = LotteryPayoutStatus.Paid
        });

        var winners = await _repository.GetByRoundKeyAsync(Key("2026-01-01"));

        winners.Count.ShouldBe(2);
        winners.Select(w => w.DisplayName).ShouldBe(new[] { "Karya", "Uma" }, ignoreOrder: true);
    }

    [Fact]
    public async Task UpdateAsync_RecordsPayout()
    {
        var actorDiscordId = ulong.Parse(GenerateRandomDiscordId());
        var winner = new LotteryWinner
        {
            RoundKey = Key("2026-07-28"),
            DiscordId = ulong.Parse(GenerateRandomDiscordId()),
            DisplayName = "Elara",
            Guess = 94,
            GilPrize = 1100000,
            BonusItems = [],
            PayoutStatus = LotteryPayoutStatus.Pending
        };
        await _repository.CreateAsync(winner);

        winner.PayoutStatus = LotteryPayoutStatus.Paid;
        winner.PayoutActorDiscordId = actorDiscordId;
        winner.PayoutAt = new DateTime(2026, 7, 29, 12, 0, 0, DateTimeKind.Utc);
        winner.PayoutNote = "paid in game";
        await _repository.UpdateAsync(winner.Id, winner);

        var stored = (await _repository.GetByRoundKeyAsync(Key("2026-07-28"))).Single();
        stored.PayoutStatus.ShouldBe(LotteryPayoutStatus.Paid);
        stored.PayoutActorDiscordId.ShouldBe(actorDiscordId);
        stored.PayoutAt.ShouldBe(new DateTime(2026, 7, 29, 12, 0, 0, DateTimeKind.Utc));
        stored.PayoutNote.ShouldBe("paid in game");
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsWinnersFromTheNewestRoundsFirst()
    {
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-07-21"), DiscordId = null, DisplayName = "Older", Guess = 10, GilPrize = 1000000,
            BonusItems = [], PayoutStatus = LotteryPayoutStatus.Paid
        });
        await _repository.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-07-28"), DiscordId = null, DisplayName = "Newer", Guess = 20, GilPrize = 1000000,
            BonusItems = [], PayoutStatus = LotteryPayoutStatus.Paid
        });

        var latest = await _repository.GetLatestAsync(1);

        latest.Count.ShouldBe(1);
        latest[0].DisplayName.ShouldBe("Newer");
    }

    [Fact]
    public async Task GetHistoryCountsAsync_CountsRowsDistinctRoundsAndTheNewestRound()
    {
        (await _repository.GetHistoryCountsAsync()).ShouldBe(new LotteryWinnerHistoryCounts(0, 0, null));

        await _repository.CreateAsync(new LotteryWinner { RoundKey = Key("2025-01-07"), DisplayName = "A" });
        await _repository.CreateAsync(new LotteryWinner { RoundKey = Key("2025-01-07"), DisplayName = "B" });
        await _repository.CreateAsync(new LotteryWinner { RoundKey = Key("2026-03-10"), DisplayName = "C" });
        await _repository.CreateAsync(new LotteryWinner { RoundKey = Key("2025-12-30"), DisplayName = "D" });

        (await _repository.GetHistoryCountsAsync()).ShouldBe(new LotteryWinnerHistoryCounts(4, 3, Key("2026-03-10")));
    }

    [Fact]
    public async Task TrySetPayoutAsync_AppliesOnlyFromTheExpectedStatus()
    {
        var winner = new LotteryWinner
        {
            RoundKey = Key("2026-03-10"), DiscordId = 42, DisplayName = "A", BonusItems = ["Mount", "Minion"],
            PayoutStatus = LotteryPayoutStatus.Pending
        };
        await _repository.CreateAsync(winner);

        var paid = await _repository.TrySetPayoutAsync(winner.Id, winner.RoundKey, LotteryPayoutStatus.Pending,
            LotteryPayoutStatus.Paid, 7, DateTime.UtcNow, "sent", []);
        paid.ShouldNotBeNull();
        paid!.PayoutStatus.ShouldBe(LotteryPayoutStatus.Paid);
        paid.PayoutActorDiscordId.ShouldBe(7ul);

        // A second admin acting on the stale "pending" view loses instead of overwriting.
        (await _repository.TrySetPayoutAsync(winner.Id, winner.RoundKey, LotteryPayoutStatus.Pending,
            LotteryPayoutStatus.Forfeited, 8, DateTime.UtcNow, null, [])).ShouldBeNull();

        var forfeited = await _repository.TrySetPayoutAsync(winner.Id, winner.RoundKey, LotteryPayoutStatus.Paid,
            LotteryPayoutStatus.Forfeited, 8, DateTime.UtcNow, null, ["Mount"]);
        forfeited!.BonusItems.ShouldBe(["Minion"]);
    }

    [Fact]
    public async Task TryAddBonusItemAsync_AddsOnce_AndRefusesAForfeitedWinner()
    {
        var winner = new LotteryWinner { RoundKey = Key("2026-03-10"), DiscordId = 42, DisplayName = "A" };
        await _repository.CreateAsync(winner);

        await _repository.TryAddPrizeItemAsync(winner.Id, winner.RoundKey, "Mount");
        var again = await _repository.TryAddPrizeItemAsync(winner.Id, winner.RoundKey, "Mount");
        again!.BonusItems.ShouldBe(["Mount"]);

        await _repository.TrySetPayoutAsync(winner.Id, winner.RoundKey, LotteryPayoutStatus.Pending,
            LotteryPayoutStatus.Forfeited, 1, DateTime.UtcNow, null, []);
        (await _repository.TryAddPrizeItemAsync(winner.Id, winner.RoundKey, "Minion")).ShouldBeNull();
    }
}
