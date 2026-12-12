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
public class LotteryPotLedgerRepositoryTests : MongoDbTest
{
    private ILotteryPotLedgerRepository _repository = null!;

    public LotteryPotLedgerRepositoryTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _repository = new LotteryPotLedgerRepository(mongoClient, databaseOptions);
    }

    [Fact]
    public async Task CreateAsync_PersistsOpeningBalanceWithoutRoundKey()
    {
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = null,
            Type = LotteryPotLedgerType.Correction,
            Amount = 21000000,
            Reason = "opening balance from manual history",
            BalanceAfter = 21000000,
            IdempotencyKey = "opening-balance"
        });

        var stored = await _repository.GetByIdempotencyKeyAsync("opening-balance");

        stored.ShouldNotBeNull();
        stored!.RoundKey.ShouldBeNull();
        stored.Type.ShouldBe(LotteryPotLedgerType.Correction);
        stored.Amount.ShouldBe(21000000);
        stored.BalanceAfter.ShouldBe(21000000);
        stored.Reason.ShouldBe("opening balance from manual history");
        stored.ActorDiscordId.ShouldBeNull();
    }

    [Fact]
    public async Task GetByIdempotencyKeyAsync_ReturnsNull_WhenNoEntryHasThatKey()
    {
        var stored = await _repository.GetByIdempotencyKeyAsync("round:2026-07-21:reset");

        stored.ShouldBeNull();
    }

    [Fact]
    public async Task CreateAsync_Fails_WhenIdempotencyKeyIsDuplicated()
    {
        await _repository.EnsureIndexesAsync();
        var entry = new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-21"),
            Type = LotteryPotLedgerType.Reset,
            Amount = -21000000,
            Reason = "pot paid out",
            BalanceAfter = 1000000,
            IdempotencyKey = "round:2026-07-21:reset"
        };
        await _repository.CreateAsync(entry);

        var duplicate = new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-21"),
            Type = LotteryPotLedgerType.Reset,
            Amount = -21000000,
            Reason = "retry of the same operation",
            BalanceAfter = 1000000,
            IdempotencyKey = "round:2026-07-21:reset"
        };

        await Should.ThrowAsync<MongoWriteException>(async () => await _repository.CreateAsync(duplicate));
    }

    [Fact]
    public async Task GetByRoundKeyAsync_ReturnsEntriesOfThatRoundOldestFirst()
    {
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-21"), Type = LotteryPotLedgerType.Payout, Amount = -21000000, Reason = "payout",
            BalanceAfter = 0, IdempotencyKey = "round:2026-07-21:payout"
        });
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-21"), Type = LotteryPotLedgerType.Reset, Amount = 1000000, Reason = "reset",
            BalanceAfter = 1000000, IdempotencyKey = "round:2026-07-21:reset"
        });
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-28"), Type = LotteryPotLedgerType.WeeklyIncrement, Amount = 1000000,
            Reason = "no winner", BalanceAfter = 2000000, IdempotencyKey = "round:2026-07-28:increment"
        });

        var entries = await _repository.GetByRoundKeyAsync(Key("2026-07-21"));

        entries.Count.ShouldBe(2);
        entries[0].Type.ShouldBe(LotteryPotLedgerType.Payout);
        entries[1].Type.ShouldBe(LotteryPotLedgerType.Reset);
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsNewestEntryAndSkipsNothing()
    {
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = null, Type = LotteryPotLedgerType.Correction, Amount = 21000000, Reason = "opening",
            BalanceAfter = 21000000, IdempotencyKey = "opening-balance"
        });
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            RoundKey = Key("2026-07-28"), Type = LotteryPotLedgerType.Riddle, Amount = 5000000, Reason = "riddle",
            BalanceAfter = 26000000, IdempotencyKey = "riddle:1"
        });

        var latest = await _repository.GetLatestAsync(1);

        latest.Count.ShouldBe(1);
        latest[0].IdempotencyKey.ShouldBe("riddle:1");
    }

    [Fact]
    public async Task AppendChainedAsync_ConcurrentAppends_EachBuildOnTheBalanceBeforeThem()
    {
        await _repository.EnsureIndexesAsync();

        // Ten writers race on the same head. Without the sequence guard several would compute their BalanceAfter from
        // the same balance and the pot would lose increments.
        await Task.WhenAll(Enumerable.Range(1, 10).Select(index => Task.Run(() =>
            _repository.AppendChainedAsync(
                new LotteryPotLedgerEntry { Type = LotteryPotLedgerType.Donation, IdempotencyKey = $"donation:{index}" },
                (entry, balance) =>
                {
                    entry.Amount = 100;
                    entry.BalanceAfter = balance + 100;
                }, 1_000_000))));

        var head = await _repository.GetHeadAsync();
        head.ShouldNotBeNull();
        head!.BalanceAfter.ShouldBe(1_001_000);
        head.Sequence.ShouldBe(10);

        var all = (await _repository.GetAsync()).OrderBy(e => e.Sequence).ToList();
        all.Select(e => e.Sequence).ShouldBe(Enumerable.Range(1, 10).Select(i => (long?)i));
        all.Select(e => e.BalanceAfter).ShouldBe(Enumerable.Range(1, 10).Select(i => 1_000_000L + i * 100));
    }

    [Fact]
    public async Task AppendChainedAsync_ChainsOntoAnUnsequencedOpeningBalance()
    {
        await _repository.EnsureIndexesAsync();

        // The opening balance is inserted by hand (docs/lottery/manual-seed.md) and has no Sequence.
        await _repository.CreateAsync(new LotteryPotLedgerEntry
        {
            Type = LotteryPotLedgerType.Correction, Amount = 21_000_000, BalanceAfter = 21_000_000,
            IdempotencyKey = "opening-balance"
        });

        var appended = await _repository.AppendChainedAsync(
            new LotteryPotLedgerEntry { Type = LotteryPotLedgerType.WeeklyIncrement, IdempotencyKey = "w:1" },
            (entry, balance) =>
            {
                entry.Amount = 500_000;
                entry.BalanceAfter = balance + 500_000;
            }, 1_000_000);

        appended.Sequence.ShouldBe(1);
        appended.BalanceAfter.ShouldBe(21_500_000);
        (await _repository.GetHeadAsync())!.IdempotencyKey.ShouldBe("w:1");
    }

    [Fact]
    public async Task AppendChainedAsync_ReturnsTheStoredEntry_WhenTheIdempotencyKeyExists()
    {
        await _repository.EnsureIndexesAsync();

        var calls = 0;
        void Apply(LotteryPotLedgerEntry entry, long balance)
        {
            calls++;
            entry.Amount = 100;
            entry.BalanceAfter = balance + 100;
        }

        var first = await _repository.AppendChainedAsync(
            new LotteryPotLedgerEntry { Type = LotteryPotLedgerType.Payout, IdempotencyKey = "payout:x" }, Apply, 1_000);
        var second = await _repository.AppendChainedAsync(
            new LotteryPotLedgerEntry { Type = LotteryPotLedgerType.Payout, IdempotencyKey = "payout:x" }, Apply, 1_000);

        second.Id.ShouldBe(first.Id);
        calls.ShouldBe(1);
        (await _repository.GetAsync()).Count.ShouldBe(1);
    }
}
