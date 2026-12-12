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
public class LotteryPrizePoolRepositoryTests : MongoDbTest
{
    private ILotteryPrizePoolRepository _repository = null!;

    public LotteryPrizePoolRepositoryTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _repository = new LotteryPrizePoolRepository(mongoClient, databaseOptions);
    }

    [Fact]
    public async Task CreateAsync_PersistsInPoolPrize()
    {
        await _repository.CreateAsync(new LotteryPrize
        {
            Name = "Fuax Mount",
            Status = LotteryPrizePoolStatus.InPool,
            AddedAt = new DateTime(2026, 7, 21, 18, 0, 0, DateTimeKind.Utc)
        });

        var inPool = await _repository.GetInPoolAsync();

        inPool.Count.ShouldBe(1);
        inPool[0].Name.ShouldBe("Fuax Mount");
        inPool[0].Status.ShouldBe(LotteryPrizePoolStatus.InPool);
        inPool[0].AwardedToDiscordId.ShouldBeNull();
        inPool[0].AwardedToName.ShouldBeNull();
        inPool[0].AwardedRoundKey.ShouldBeNull();
        inPool[0].AddedByDiscordId.ShouldBeNull();
    }

    [Fact]
    public async Task GetInPoolAsync_ExcludesAwardedPrizes()
    {
        var prize = new LotteryPrize
        {
            Name = "Yan",
            Status = LotteryPrizePoolStatus.InPool,
            AddedAt = new DateTime(2026, 7, 21, 18, 0, 0, DateTimeKind.Utc)
        };
        await _repository.CreateAsync(prize);

        prize.Status = LotteryPrizePoolStatus.Awarded;
        prize.AwardedToDiscordId = ulong.Parse(GenerateRandomDiscordId());
        prize.AwardedToName = "Siegward";
        prize.AwardedRoundKey = Key("2026-07-21");
        await _repository.UpdateAsync(prize.Id, prize);

        var inPool = await _repository.GetInPoolAsync();
        var awarded = await _repository.GetByAwardedRoundKeyAsync(Key("2026-07-21"));

        inPool.ShouldBeEmpty();
        awarded.Count.ShouldBe(1);
        awarded[0].Name.ShouldBe("Yan");
        awarded[0].AwardedToName.ShouldBe("Siegward");
        awarded[0].AwardedToDiscordId.ShouldBe(prize.AwardedToDiscordId);
    }

    [Fact]
    public async Task GetInPoolAsync_ReturnsOnlyInPoolPrizes()
    {
        await _repository.CreateAsync(new LotteryPrize
        {
            Name = "Cosmic Mount", Status = LotteryPrizePoolStatus.InPool,
            AddedAt = new DateTime(2026, 7, 21, 18, 0, 0, DateTimeKind.Utc)
        });
        await _repository.CreateAsync(new LotteryPrize
        {
            Name = "Chaotic Mount", Status = LotteryPrizePoolStatus.Awarded,
            AddedAt = new DateTime(2026, 6, 21, 18, 0, 0, DateTimeKind.Utc), AwardedRoundKey = Key("2026-06-21")
        });

        var inPool = await _repository.GetInPoolAsync();

        inPool.Count.ShouldBe(1);
        inPool[0].Name.ShouldBe("Cosmic Mount");
    }

    [Fact]
    public async Task TryAwardAsync_LetsOnlyOneAssignmentWin()
    {
        var prize = new LotteryPrize { Name = "Mount", AddedAt = DateTime.UtcNow };
        await _repository.CreateAsync(prize);

        var results = await Task.WhenAll(
            _repository.TryAwardAsync(prize.Id, 1, "A", Key("2026-03-10"), 9001, DateTime.UtcNow),
            _repository.TryAwardAsync(prize.Id, 2, "B", Key("2026-03-10"), 9001, DateTime.UtcNow));

        results.Count(result => result is not null).ShouldBe(1);
        (await _repository.CountInPoolAsync()).ShouldBe(0);
        (await _repository.TryDeleteInPoolAsync(prize.Id)).ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnToPoolAsync_ReturnsOnlyPrizesStillAwardedToThatWinner()
    {
        var mine = new LotteryPrize { Name = "Mount", AddedAt = DateTime.UtcNow };
        var theirs = new LotteryPrize { Name = "Minion", AddedAt = DateTime.UtcNow };
        await _repository.CreateAsync(mine);
        await _repository.CreateAsync(theirs);
        await _repository.TryAwardAsync(mine.Id, 1, "A", Key("2026-03-10"), 9001, DateTime.UtcNow);
        await _repository.TryAwardAsync(theirs.Id, 2, "B", Key("2026-03-10"), 9001, DateTime.UtcNow);

        (await _repository.ReturnToPoolAsync([mine.Id, theirs.Id], 1)).ShouldBe(1);

        var returned = await _repository.GetAsync(mine.Id);
        returned!.Status.ShouldBe(LotteryPrizePoolStatus.InPool);
        returned.AwardedToDiscordId.ShouldBeNull();
        returned.AwardedRoundKey.ShouldBeNull();
        (await _repository.GetAsync(theirs.Id))!.Status.ShouldBe(LotteryPrizePoolStatus.Awarded);
    }
}
