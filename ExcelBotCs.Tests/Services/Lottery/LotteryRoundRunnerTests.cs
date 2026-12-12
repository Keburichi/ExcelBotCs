using ExcelBotCs.Database;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.Database;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.API.Interfaces;
using ExcelBotCs.Services.Discord.Interfaces;
using ExcelBotCs.Services.Lottery;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Services.Lottery.Records;
using ExcelBotCs.TestFramework.Database;
using ExcelBotCs.Tests.Utils;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Moq;
using static ExcelBotCs.Tests.Utils.TestRoundKeys;

namespace ExcelBotCs.Tests.Services.Lottery;

/// <summary>
///     The round engine against a real Mongo and a fake clock: the full round with and without a winner, the double
///     claim, restart resume, catch-up selection, skip, void, dry run and the retry after a draw or announcement
///     failure. The hosted scheduler is stripped by <see cref="Utils.IntegrationTestBase" />, so these tests invoke the
///     runner directly, exactly as the scheduler does.
/// </summary>
[Collection("MongoDB")]
public class LotteryRoundRunnerTests : MongoDbTest
{
    private const long BasePot = 1_000_000;
    private const long Increment = 1_000_000;

    private static readonly DateTimeOffset DefaultNow = TestInstants.Utc("2026-11-10T19:00:00");

    private ILotteryGuessRepository _guesses = null!;
    private IExtraLotteryGuessRepository _extraGuesses = null!;
    private IMongoCollection<ExtraLotteryGuess> _extraGuessCollection = null!;
    private LotteryEntryRepository _entries = null!;
    private LotteryRoundRepository _rounds = null!;
    private LotteryWinnerRepository _winners = null!;
    private LotteryPotLedgerRepository _ledger = null!;
    private LotteryAwardRepository _awards = null!;
    private LotteryPrizePoolRepository _prizes = null!;
    private Mock<IDiscordMessageService> _messages = null!;
    private LotteryPrizeAwarder _awarder = null!;
    private FlakyLotteryEntryRepository _flakyEntries = null!;

    private FakeTimeProvider _time = null!;
    private StubLotterySettingsService _settings = null!;
    private FakeLotteryNumberGenerator _numbers = null!;
    private FakeLotteryAnnouncementPublisher _publisher = null!;
    private FakeLotteryAlertService _alerts = null!;
    private Mock<IMemberService> _members = null!;
    private LotteryPotLedgerService _pot = null!;
    private LotteryRoundRunner _runner = null!;

    public LotteryRoundRunnerTests(MongoDbFixture fixture) : base(fixture)
    {
    }

    protected override void InitializeRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
    {
        _guesses = new LotteryGuessRepository(mongoClient, databaseOptions);
        _extraGuesses = new ExtraLotteryGuessRepository(mongoClient, databaseOptions);
        // CreateAsync stamps the wall clock; the grant tests need a timestamp on the fake clock's timeline.
        _extraGuessCollection = mongoClient.GetDatabase(databaseOptions.Value.DatabaseName)
            .GetCollection<ExtraLotteryGuess>("extra_lottery_guesses");
        _entries = new LotteryEntryRepository(mongoClient, databaseOptions);
        _rounds = new LotteryRoundRepository(mongoClient, databaseOptions);
        _winners = new LotteryWinnerRepository(mongoClient, databaseOptions);
        _ledger = new LotteryPotLedgerRepository(mongoClient, databaseOptions);
        _awards = new LotteryAwardRepository(mongoClient, databaseOptions);
        _prizes = new LotteryPrizePoolRepository(mongoClient, databaseOptions);
        _flakyEntries = new FlakyLotteryEntryRepository(_entries);
    }

    protected override async Task OnAfterInitializeAsync()
    {
        // Production creates these through the index migration. The unique RoundKey and IdempotencyKey indexes are
        // load-bearing for idempotency, so the tests mirror the deployed state instead of racing without them.
        await _rounds.EnsureIndexesAsync();
        await _entries.EnsureIndexesAsync();
        await _winners.EnsureIndexesAsync();
        await _ledger.EnsureIndexesAsync();
        await _awards.EnsureIndexesAsync();

        _time = new FakeTimeProvider(DefaultNow);
        _settings = new StubLotterySettingsService(TestLotterySettings.Create(basePot: BasePot,
            weeklyIncrement: Increment));
        _numbers = new FakeLotteryNumberGenerator();
        _publisher = new FakeLotteryAnnouncementPublisher();
        _alerts = new FakeLotteryAlertService();
        _messages = new Mock<IDiscordMessageService>();
        _members = new Mock<IMemberService>();
        _members.Setup(service => service.GetByDiscordIds(It.IsAny<IEnumerable<ulong>>()))
            .ReturnsAsync((IEnumerable<ulong> ids) => ids
                .Select(id => new Member { DiscordId = id.ToString(), DiscordName = $"Member {id}" })
                .ToList());

        BuildRunner();
    }

    private void BuildRunner(ILotteryEntryRepository? entries = null,
        LotteryStartupCheckService? startupCheck = null)
    {
        _pot = new LotteryPotLedgerService(_ledger, Mock.Of<ILogger<LotteryPotLedgerService>>());
        _awarder = new LotteryPrizeAwarder(_prizes, _winners, _messages.Object, _time,
            Mock.Of<ILogger<LotteryPrizeAwarder>>());
        _runner = new LotteryRoundRunner(_settings, _rounds, entries ?? _flakyEntries, _winners, _pot, _guesses,
            _extraGuesses, _members.Object, _numbers, _publisher, _time, Mock.Of<ILogger<LotteryRoundRunner>>(),
            startupCheck ?? TestStartupCheck.Healthy(), _alerts, _awarder);
    }

    /// <summary>Runs the real background startup wrapper so the gate sees the result production would see.</summary>
    private static async Task<LotteryStartupCheckService> StartupCheckServiceAsync(
        LotteryStartupResult? result = null)
    {
        var check = new Mock<ILotteryStartupCheck>();
        if (result is null)
            check.Setup(c => c.CheckAsync(It.IsAny<CancellationToken>()))
                .Returns(new TaskCompletionSource<LotteryStartupResult>().Task);
        else
            check.Setup(c => c.CheckAsync(It.IsAny<CancellationToken>())).ReturnsAsync(result);

        var service = new LotteryStartupCheckService(check.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<LotteryStartupCheckService>.Instance);
        await service.StartAsync(CancellationToken.None);

        return service;
    }

    #region Scheduled round

    [Fact]
    public async Task TickAsync_OnTheRunDayWithAWinner_DrawsSplitsAndCompletes()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        var winnerId = 7001UL;
        var otherId = 7002UL;
        await SeedGuessAsync(winnerId, 50);
        await SeedGuessAsync(otherId, 17);
        _numbers.DefaultNumber = 50;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);

        var round = await ReadRoundAsync("2026-11-10");
        round.ShouldNotBeNull();
        round!.Status.ShouldBe(LotteryRoundStatus.Completed);
        round.WinningNumber.ShouldBe(50);
        round.PotBefore.ShouldBe(BasePot);
        round.PotAfter.ShouldBe(BasePot);
        round.RunAt.ShouldNotBeNull();

        // The guess set is frozen into lottery_entries before the number is chosen.
        var entries = await _entries.GetByRoundKeyAsync(Key("2026-11-10"));
        entries.Count.ShouldBe(2);

        var winner = (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
        winner.DiscordId.ShouldBe(winnerId);
        winner.DisplayName.ShouldBe("Member 7001");
        winner.Guess.ShouldBe(50);
        winner.GilPrize.ShouldBe(BasePot);
        winner.PayoutStatus.ShouldBe(LotteryPayoutStatus.Pending);
        winner.BonusItems.ShouldBeEmpty();

        // A win: the prize is debited and the pot returns to the base.
        await AssertLedgerAsync("2026-11-10", -BasePot, [LotteryPotLedgerType.Payout, LotteryPotLedgerType.Reset]);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);

        // The live guesses are cleared only once the round is completed.
        (await _guesses.GetAsync()).ShouldBeEmpty();

        _publisher.Published.ShouldHaveSingleItem();
        _publisher.Published[0].DryRun.ShouldBeFalse();
        _publisher.Published[0].Winners.ShouldHaveSingleItem();
        _publisher.Published[0].Round.WinningNumber.ShouldBe(50);
    }

    [Fact]
    public async Task TickAsync_WithoutAWinner_GrowsThePotByTheIncrement()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 17);
        _numbers.DefaultNumber = 50;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);

        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Completed);
        round.PotBefore.ShouldBe(BasePot);
        round.PotAfter.ShouldBe(BasePot + Increment);
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeEmpty();

        await AssertLedgerAsync("2026-11-10", Increment, [LotteryPotLedgerType.WeeklyIncrement]);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);

        // No winner still clears the guesses: the round completed.
        (await _guesses.GetAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task TickAsync_WithZeroGuesses_StillDrawsAndNoOneWins()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _numbers.DefaultNumber = 42;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);
        var round = await ReadRoundAsync("2026-11-10");
        round!.WinningNumber.ShouldBe(42);
        round.Status.ShouldBe(LotteryRoundStatus.Completed);
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeEmpty();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);
    }

    [Fact]
    public async Task TickAsync_ASecondTickForTheSameSlot_DoesNotDrawAgain()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;

        var first = await _runner.TickAsync();
        var second = await _runner.TickAsync();

        first.Action.ShouldBe(LotteryRunDisposition.Ran);
        second.Action.ShouldBe(LotteryTickAction.Nothing);
        _numbers.Draws.ShouldBe(1);
        _publisher.Published.Count.ShouldBe(1);

        var rounds = await _rounds.GetLatestAsync(10);
        rounds.Count(round => round.RoundKey == Key("2026-11-10")).ShouldBe(1);
    }

    [Fact]
    public async Task TickAsync_WithAnOddPotAndTwoWinners_GivesTheRemainderToTheEarliestEntry()
    {
        await SeedCompletedRoundAsync("2026-11-03");

        // A top-up makes the pot 1,000,001 Gil: it does not divide evenly between two winners.
        await _pot.AppendAsync(null, LotteryPotLedgerType.Correction, 1, BasePot + 1, "test top-up", null,
            "test:odd-pot");

        var earlyId = 7100UL;
        var lateId = 7101UL;
        await SeedGuessAsync(lateId, 50, "2026-11-01T12:00:00");
        await SeedGuessAsync(earlyId, 50, "2026-11-01T10:00:00");
        _numbers.DefaultNumber = 50;

        await _runner.TickAsync();

        var winners = await _winners.GetByRoundKeyAsync(Key("2026-11-10"));
        winners.Count.ShouldBe(2);
        winners.Single(winner => winner.DiscordId == earlyId).GilPrize.ShouldBe(500_001);
        winners.Single(winner => winner.DiscordId == lateId).GilPrize.ShouldBe(500_000);
        winners.Sum(winner => winner.GilPrize).ShouldBe(BasePot + 1);

        // The payout debits exactly the pot at the draw, then the reset returns the base.
        var payout = await _ledger.GetByIdempotencyKeyAsync("2026-11-10:payout");
        payout!.Amount.ShouldBe(-(BasePot + 1));
        var reset = await _ledger.GetByIdempotencyKeyAsync("2026-11-10:reset");
        reset!.Amount.ShouldBe(BasePot);

        var round = await ReadRoundAsync("2026-11-10");
        round!.PotAfter.ShouldBe(BasePot);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
    }

    [Fact]
    public async Task TickAsync_AWinnerWhoLeftTheFc_StillWinsWithTheStoredName()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        var winnerId = 7200UL;
        await SeedGuessAsync(winnerId, 50);
        _numbers.DefaultNumber = 50;
        _members.Setup(service => service.GetByDiscordIds(It.IsAny<IEnumerable<ulong>>()))
            .ReturnsAsync((IEnumerable<ulong> ids) => ids
                .Select(id => new Member { DiscordId = id.ToString(), DiscordName = "Gone Member" })
                .ToList());

        await _runner.TickAsync();

        var winner = (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
        winner.DisplayName.ShouldBe("Gone Member");
        winner.PayoutStatus.ShouldBe(LotteryPayoutStatus.Pending);
    }

    #endregion

    #region Manual run and claims

    [Fact]
    public async Task RunNowAsync_WhenTheDueRoundAlreadyRan_ReturnsAlreadyRun()
    {
        await SeedCompletedRoundAsync("2026-11-10");

        var result = await _runner.RunNowAsync(9001UL);

        result.Disposition.ShouldBe(LotteryRunDisposition.AlreadyRun);
        _numbers.Draws.ShouldBe(0);
        (await _rounds.GetAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunNowAsync_WhenTheDueRoundWasNeverScheduled_RunsItWithTheAdminAsActor()
    {
        _numbers.DefaultNumber = 50;
        await SeedGuessAsync(7001UL, 50);

        var result = await _runner.RunNowAsync(9001UL);

        result.Disposition.ShouldBe(LotteryRunDisposition.Ran);
        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Completed);
        round.WinningNumber.ShouldBe(50);
    }

    [Fact]
    public async Task RunNowAsync_TwiceInParallel_DrawsOnceAndRejectsTheSecondClaim()
    {
        _numbers.DefaultNumber = 50;
        await SeedGuessAsync(7001UL, 50);

        var results = await Task.WhenAll(
            _runner.RunNowAsync(9001UL),
            _runner.RunNowAsync(9002UL));

        results.Count(result => result.Disposition == LotteryRunDisposition.Ran).ShouldBe(1);
        results.Count(result => result.Disposition != LotteryRunDisposition.Ran).ShouldBe(1);
        _numbers.Draws.ShouldBe(1);
        (await _rounds.GetAsync()).ShouldHaveSingleItem();
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunNowAsync_WhileAFailedRoundBlocks_ReturnsBlocked()
    {
        await CreateRoundAsync("2026-11-03", LotteryRoundStatus.Failed, LotteryFailedStep.Announcement, attempts: 7);

        var result = await _runner.RunNowAsync(9001UL);

        result.Disposition.ShouldBe(LotteryRunDisposition.Blocked);
        _numbers.Draws.ShouldBe(0);
    }

    [Fact]
    public async Task TickAsync_WhileARoundIsPending_BlocksTheNextScheduledRound()
    {
        await CreateRoundAsync("2026-11-03", LotteryRoundStatus.Failed, LotteryFailedStep.Announcement, attempts: 7);
        _time.Set(TestInstants.Utc("2026-11-10T19:05:00"));

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Blocked);
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeNull();
    }

    [Fact]
    public async Task TickAsync_AStaleDrawingRound_ResumesWithoutDrawingASecondNumber()
    {
        // Simulates a crash after the number was stored: the round is still `drawing`, the entries are frozen.
        var round = await CreateRoundAsync("2026-11-10", LotteryRoundStatus.Drawing);
        round.WinningNumber = 50;
        round.RunAt = TestInstants.UtcTime("2026-11-10T19:00:00");
        round.PotBefore = BasePot;
        round.ClaimedAt = TestInstants.UtcTime("2026-11-09T19:00:00");
        await _rounds.UpsertAsync(round);

        await _entries.AddIfMissingAsync(new LotteryEntry { RoundKey = Key("2026-11-10"), DiscordId = 7001UL, Number = 50 });

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);
        _numbers.Draws.ShouldBe(0);
        var resumed = await ReadRoundAsync("2026-11-10");
        resumed!.Status.ShouldBe(LotteryRoundStatus.Completed);
        resumed.WinningNumber.ShouldBe(50);
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
    }

    #endregion

    #region Catch-up, skip and restart

    [Fact]
    public async Task TickAsync_AfterThreeMissedWeeks_SkipsTheOlderDatesAndRunsTheMostRecentOnce()
    {
        await SeedCompletedRoundAsync("2026-10-13");
        _time.Set(TestInstants.Utc("2026-11-05T12:00:00")); // Thursday after three missed Tuesdays.
        _numbers.DefaultNumber = 50;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);

        var skipped = (await _rounds.GetAsync()).Where(round => round.Status == LotteryRoundStatus.Skipped)
            .Select(round => round.RoundKey).OrderBy(key => key).ToList();
        skipped.ShouldBe([Key("2026-10-20"), Key("2026-10-27")]);

        var ran = await ReadRoundAsync("2026-11-03");
        ran!.Status.ShouldBe(LotteryRoundStatus.Completed);

        // Skipped dates never grow the pot: only the one completed no-win draw did.
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);
        var increments = (await _ledger.GetByRoundKeyAsync(Key("2026-11-03")))
            .Count(entry => entry.Type == LotteryPotLedgerType.WeeklyIncrement);
        increments.ShouldBe(1);
    }

    [Fact]
    public async Task TickAsync_WithNoRoundsMidWeek_WaitsForTheNextSlot()
    {
        _time.Set(TestInstants.Utc("2026-11-05T12:00:00"));

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Nothing);
        (await _rounds.GetAsync()).ShouldBeEmpty();
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task TickAsync_WithNoRoundsLaterOnTheRunDay_RunsImmediately()
    {
        _time.Set(TestInstants.Utc("2026-11-10T20:30:00"));
        _numbers.DefaultNumber = 50;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task SkipAsync_DoesNotDrawDoesNotTouchThePotAndCarriesTheGuesses()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        await _extraGuesses.CreateAsync(new ExtraLotteryGuess { DiscordId = 7001UL, Reason = "event" });
        _time.Set(TestInstants.Utc("2026-11-09T12:00:00")); // Monday before the next Tuesday.

        var result = await _runner.SkipAsync(9001UL, "holiday");

        result.Disposition.ShouldBe(LotteryRunDisposition.Skipped);

        var skipped = await ReadRoundAsync("2026-11-10");
        skipped!.Status.ShouldBe(LotteryRoundStatus.Skipped);
        skipped.WinningNumber.ShouldBeNull();

        // Guesses carry; the weekly allowance is not reset because nothing is flushed.
        (await _guesses.GetAsync()).ShouldHaveSingleItem();
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem();

        // No draw, no pot movement, and not even the opening balance is written.
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
        (await _winners.GetAsync()).ShouldBeEmpty();
        _numbers.Draws.ShouldBe(0);
    }

    [Fact]
    public async Task TickAsync_AfterASkip_DoesNotRunTheSkippedDate()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _time.Set(TestInstants.Utc("2026-11-09T12:00:00"));
        await _runner.SkipAsync(9001UL);

        _time.Set(TestInstants.Utc("2026-11-10T19:05:00"));
        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Nothing);
        _numbers.Draws.ShouldBe(0);
    }

    #endregion

    #region Failures and retries

    [Fact]
    public async Task TickAsync_DrawFailure_StaysDrawingWithTheDocumentedBackoffAndNeverRedraws()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _flakyEntries.FailuresRemaining = 1;

        var failed = await _runner.TickAsync();

        failed.Action.ShouldBe(LotteryRunDisposition.Retrying);
        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Drawing);
        round.FailedStep.ShouldBe(LotteryFailedStep.Draw);
        round.Attempts.ShouldBe(1);
        round.NextRetryAt.ShouldBe(TestInstants.UtcTime("2026-11-10T19:00:30"));
        round.LastError.ShouldNotBeNull();
        round.WinningNumber.ShouldBeNull();

        var waiting = await _runner.TickAsync();
        waiting.Action.ShouldBe(LotteryTickAction.WaitingForRetry);

        _time.Advance(TimeSpan.FromSeconds(31));
        var resumed = await _runner.TickAsync();

        resumed.Action.ShouldBe(LotteryRunDisposition.Ran);
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        _numbers.Draws.ShouldBe(1);
    }

    [Fact]
    public async Task TickAsync_PublisherFailure_StaysDrawnAndRetriesTheSameResultWithoutRedrawing()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _publisher.PublishFailure = new InvalidOperationException("Discord is down");

        var failed = await _runner.TickAsync();

        failed.Action.ShouldBe(LotteryRunDisposition.Drawn);
        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Drawn);
        round.FailedStep.ShouldBe(LotteryFailedStep.Announcement);
        round.Attempts.ShouldBe(1);
        round.WinningNumber.ShouldBe(50);
        round.PotAfter.ShouldBe(BasePot);
        round.PostingStartedAt.ShouldNotBeNull();
        round.NextRetryAt.ShouldNotBeNull();

        // A scheduled retry is not a needs-admin state: it must not ping the admins.
        _alerts.Alerts.ShouldBeEmpty();

        // The same result is retried: no second number, no second winner, no second ledger movement.
        _publisher.PublishFailure = null;
        _time.Set(round.NextRetryAt!.Value);
        var resumed = await _runner.TickAsync();

        resumed.Action.ShouldBe(LotteryRunDisposition.Ran);
        _numbers.Draws.ShouldBe(1);
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
        (await _ledger.GetByRoundKeyAsync(Key("2026-11-10"))).Count(entry =>
            entry.Type == LotteryPotLedgerType.Payout).ShouldBe(1);
        _publisher.Published.ShouldHaveSingleItem();
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task TickAsync_AnnouncementThatCannotBePostedWithinTheWindow_FailsWithoutRedrawing()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _publisher.PublishFailure = new InvalidOperationException("Discord is down");

        await _runner.TickAsync();

        // Two hours later the one-hour window has closed; the automatic retry is terminal.
        _time.Advance(TimeSpan.FromHours(2));
        var failed = await _runner.TickAsync();

        failed.Action.ShouldBe(LotteryRunDisposition.Failed);
        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Failed);
        round.FailedStep.ShouldBe(LotteryFailedStep.Announcement);
        round.WinningNumber.ShouldBe(50);
        _numbers.Draws.ShouldBe(1);

        // Exactly one needs-admin alert for the terminal state, carrying what an admin needs to act on.
        var alert = _alerts.Alerts.ShouldHaveSingleItem();
        alert.RoundKey.ShouldBe(Key("2026-11-10"));
        alert.FailedStep.ShouldBe(LotteryFailedStep.Announcement);
        alert.Error.ShouldNotBeNullOrWhiteSpace();
        alert.Attempts.ShouldBeGreaterThan(0);
        alert.NextRetryAt.ShouldBeNull();
        alert.NeedsAdmin.ShouldBeTrue();

        // The retry inside the window never pinged.
        _alerts.Alerts.Count.ShouldBe(1);

        // And a failed round blocks the next scheduled date.
        _time.Set(TestInstants.Utc("2026-11-17T19:05:00"));
        var blocked = await _runner.TickAsync();
        blocked.Action.ShouldBe(LotteryTickAction.Blocked);
    }

    [Fact]
    public async Task RetryAsync_AfterATerminalAnnouncementFailure_ReArmsTheWindowAndPostsTheSameResult()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _publisher.PublishFailure = new InvalidOperationException("Discord is down");
        await _runner.TickAsync();
        _time.Advance(TimeSpan.FromHours(2));
        await _runner.TickAsync();

        _publisher.PublishFailure = null;
        var retried = await _runner.RetryAsync(9001UL);

        retried.Disposition.ShouldBe(LotteryRunDisposition.Ran);
        _numbers.Draws.ShouldBe(1);
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task RetryAsync_AGuessMadeAfterTheDraw_SurvivesTheCleanupForTheNextRound()
    {
        // Spec §5.1 "no separate guess lock": a member may guess while the announcement is pending. That guess is not
        // in the frozen entries, so the round's cleanup must leave it for the next round.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _publisher.PublishFailure = new InvalidOperationException("Discord is down");
        await _runner.TickAsync();
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Drawn);

        await SeedGuessAsync(7002UL, 17, "2026-11-10T19:01:00");

        _publisher.PublishFailure = null;
        (await _runner.RetryAsync(9001UL)).Disposition.ShouldBe(LotteryRunDisposition.Ran);

        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        (await _entries.GetByRoundKeyAsync(Key("2026-11-10"))).Select(entry => entry.DiscordId).ShouldBe([7001UL]);
        var remaining = await _guesses.GetAsync();
        remaining.ShouldHaveSingleItem().DiscordId.ShouldBe(7002UL);
    }

    [Fact]
    public async Task TickAsync_ExhaustedDrawRetries_PostsOneNeedsAdminAlert()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        _flakyEntries.FailuresRemaining = 6;

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failing = await _runner.TickAsync();
            failing.Action.ShouldBe(LotteryRunDisposition.Retrying);

            var pending = await ReadRoundAsync("2026-11-10");
            pending!.NextRetryAt.ShouldNotBeNull();
            _time.Set(pending.NextRetryAt!.Value);
        }

        var terminal = await _runner.TickAsync();

        terminal.Action.ShouldBe(LotteryRunDisposition.Failed);
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Failed);

        // One alert, at the end of the backoff, and it pings because the round is terminal.
        var alert = _alerts.Alerts.ShouldHaveSingleItem();
        alert.RoundKey.ShouldBe(Key("2026-11-10"));
        alert.FailedStep.ShouldBe(LotteryFailedStep.Draw);
        alert.Attempts.ShouldBe(6);
        alert.NextRetryAt.ShouldBeNull();
        alert.NeedsAdmin.ShouldBeTrue();
    }

    [Fact]
    public async Task TickAsync_WithAPostingMarkerAndAnExistingPost_AdoptsItInsteadOfPostingAgain()
    {
        var round = await CreateRoundAsync("2026-11-10", LotteryRoundStatus.Drawn);
        round.WinningNumber = 50;
        round.RunAt = TestInstants.UtcTime("2026-11-10T19:00:00");
        round.PotBefore = BasePot;
        round.PotAfter = BasePot;
        round.PostingStartedAt = TestInstants.UtcTime("2026-11-10T19:00:10");
        await _rounds.UpsertAsync(round);
        _publisher.ExistingPostId = "existing-message";

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);
        _publisher.Published.ShouldBeEmpty();
        var completed = await ReadRoundAsync("2026-11-10");
        completed!.Status.ShouldBe(LotteryRoundStatus.Completed);
        completed.AnnouncementMessageId.ShouldBe("existing-message");
    }

    #endregion

    #region Flags and dry run

    [Fact]
    public async Task TickAsync_WhenAutomationIsDisabled_DoesNothing()
    {
        _settings.Settings = TestLotterySettings.Create(automationEnabled: false);

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Disabled);
        (await _rounds.GetAsync()).ShouldBeEmpty();
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
        _numbers.Draws.ShouldBe(0);
    }

    [Fact]
    public async Task TickAsync_WhileTheStartupCheckIsStillRunning_SchedulesNothing()
    {
        // The startup check is what proves the deployment and the stored settings are usable; until it answers, the
        // scheduler must not draw anything (spec §5.10, criterion 19).
        BuildRunner(startupCheck: await StartupCheckServiceAsync());

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Nothing);
        result.Message.ShouldContain("startup check");
        (await _rounds.GetAsync()).ShouldBeEmpty();
        _numbers.Draws.ShouldBe(0);
        _publisher.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task TickAsync_WhenStartupValidationIsDegraded_DisablesTheSchedulerAndKeepsTheData()
    {
        // Criterion 19 end to end: bad configuration degrades the startup check, and the degraded verdict is what stops
        // the schedule. The scheduler is off; nothing was drawn, written or posted.
        BuildRunner(startupCheck: await StartupCheckServiceAsync(
            LotteryStartupResult.Degraded(["DiscordBot:GuildId is not configured."])));

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Nothing);
        result.Message.ShouldContain("degraded");
        (await _rounds.GetAsync()).ShouldBeEmpty();
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
        _numbers.Draws.ShouldBe(0);
        _publisher.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task TickAsync_AfterAHealthyStartupCheck_RunsTheDueRound()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _numbers.DefaultNumber = 42;
        BuildRunner(startupCheck: await StartupCheckServiceAsync(LotteryStartupResult.Healthy));

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.Ran);
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-10")))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task TickAsync_WhenPaused_DoesNothing()
    {
        _settings.Settings = TestLotterySettings.Create(pauseAutomation: true);

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryTickAction.Paused);
        (await _rounds.GetAsync()).ShouldBeEmpty();
        _numbers.Draws.ShouldBe(0);
    }

    [Fact]
    public async Task TickAsync_DryRun_PublishesAPreviewAndWritesNothing()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        await SeedExtraGuessAsync(7001UL);
        _settings.Settings = TestLotterySettings.Create(dryRun: true);
        _numbers.DefaultNumber = 50;

        var result = await _runner.TickAsync();

        result.Action.ShouldBe(LotteryRunDisposition.DryRun);
        _publisher.Published.ShouldHaveSingleItem();
        _publisher.Published[0].DryRun.ShouldBeTrue();

        // criterion 20, the whole contract: no round, no frozen entries, no winners, no ledger movement, no pot change
        // and no guess flush. The preview is the only effect.
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeNull();
        (await _entries.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeEmpty();
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
        (await _winners.GetAsync()).ShouldBeEmpty();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
        (await _guesses.GetAsync()).ShouldHaveSingleItem();
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem();

        // The preview describes the round that would have run: the simulated winner and the pot afterwards.
        _publisher.Published[0].Round.RoundKey.ShouldBe(Key("2026-11-10"));
        _publisher.Published[0].Winners.ShouldHaveSingleItem();
        _publisher.Published[0].Winners[0].DiscordId.ShouldBe(7001UL);
        _publisher.Published[0].PotAfter.ShouldBe(BasePot);

        // The minute-by-minute tick does not post the same preview again: the persisted dry-run marker makes the planner
        // treat the previewed slot as satisfied, so there is nothing left to do for it.
        var again = await _runner.TickAsync();
        again.Action.ShouldBe(LotteryTickAction.Nothing);
        _publisher.Published.Count.ShouldBe(1);
    }

    [Fact]
    public async Task PreviewAsync_WithASingleWinner_ShowsThePoolItemsWithoutAwardingThem()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedGuessAsync(7002UL, 17);
        _numbers.DefaultNumber = 17;

        await _runner.PreviewAsync();

        _publisher.Published.ShouldHaveSingleItem().Winners.ShouldHaveSingleItem().BonusItems
            .ShouldBe(["Chaotic Mount"]);
        (await _prizes.GetInPoolAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task PreviewAsync_ForTheAdminDryRunAction_PublishesAPreviewAndWritesNothing()
    {
        // The admin "Dry run now" button goes through the same preview path as the scheduled dry-run tick; this pins
        // that manual call to the same no-write contract (criterion 20) whatever the deployment flags say.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7002UL, 17);
        await SeedExtraGuessAsync(7002UL);
        _numbers.DefaultNumber = 17;

        var result = await _runner.PreviewAsync();

        result.Disposition.ShouldBe(LotteryRunDisposition.DryRun);
        result.Message.ShouldContain("Nothing was saved");

        _publisher.Published.ShouldHaveSingleItem();
        _publisher.Published[0].DryRun.ShouldBeTrue();
        _publisher.Published[0].Winners.ShouldHaveSingleItem();

        (await _rounds.GetByRoundKeyAsync(_publisher.Published[0].Round.RoundKey)).ShouldBeNull();
        (await _entries.GetAsync()).ShouldBeEmpty();
        (await _winners.GetAsync()).ShouldBeEmpty();
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
        (await _guesses.GetAsync()).ShouldHaveSingleItem();
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TickAsync_WhenAutomationIsRolledBackWithEnabledFalse_StopsSchedulingButTheManualRunStillWorks()
    {
        // Rollback (criterion 22): flipping Lottery:Automation:Enabled to false is the whole rollback of the
        // scheduler — the draw history, the pot and the manual escape hatch all stay.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        await SeedHistoricalWinnerAsync();
        await _pot.AppendAsync(null, LotteryPotLedgerType.Correction, Increment, BasePot + Increment, "test seed",
            null, "test:rollback-seed");

        _settings.Settings = TestLotterySettings.Create(automationEnabled: false);
        _numbers.DefaultNumber = 50;

        var tick = await _runner.TickAsync();

        // The scheduler is off: nothing was drawn, scheduled, flushed or posted.
        tick.Action.ShouldBe(LotteryTickAction.Disabled);
        _numbers.Draws.ShouldBe(0);
        (await _rounds.GetAsync()).ShouldHaveSingleItem().RoundKey.ShouldBe(Key("2026-11-03"));
        (await _winners.GetAsync()).ShouldHaveSingleItem().DisplayName.ShouldBe("Historical Winner");
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);
        (await _guesses.GetAsync()).ShouldHaveSingleItem();
        _publisher.Published.ShouldBeEmpty();

        // The manual admin run is not gated by the kill switch: it is the documented escape hatch.
        var manual = await _runner.RunNowAsync(9001UL);

        manual.Disposition.ShouldBe(LotteryRunDisposition.Ran);
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-10")))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        _publisher.Published.ShouldHaveSingleItem();
        _publisher.Published[0].DryRun.ShouldBeFalse();

        // Rollback deletes nothing: the pre-existing round, historical winner and pot entry are still there.
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-03")))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        (await _winners.GetAsync()).ShouldContain(winner => winner.DisplayName == "Historical Winner");
        (await _ledger.GetByIdempotencyKeyAsync("test:rollback-seed")).ShouldNotBeNull();
    }

    #endregion

    #region Void and reschedule

    [Fact]
    public async Task VoidAsync_ReversesTheLedgerAndBlocksASilentRedraw()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        await _runner.TickAsync();

        var result = await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn");

        result.Disposition.ShouldBe(LotteryRunDisposition.Voided);

        var voided = await ReadRoundAsync("2026-11-10");
        voided!.Status.ShouldBe(LotteryRoundStatus.Voided);
        voided.VoidReason.ShouldBe("wrong number drawn");
        voided.VoidedByDiscordId.ShouldBe(9001UL);
        voided.VoidedAt.ShouldNotBeNull();

        // The payout is credited back and the reset is debited again, so the pot is the pre-draw pot.
        var reversal = await _ledger.GetByIdempotencyKeyAsync("2026-11-10:void:payout");
        reversal!.Amount.ShouldBe(BasePot);
        reversal.Type.ShouldBe(LotteryPotLedgerType.Correction);
        var resetReversal = await _ledger.GetByIdempotencyKeyAsync("2026-11-10:void:reset");
        resetReversal!.Amount.ShouldBe(-BasePot);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);

        _publisher.VoidAnnotations.ShouldHaveSingleItem();

        // Never silently re-draw the voided date, even when the next tick happens.
        var tick = await _runner.TickAsync();
        tick.Action.ShouldBe(LotteryTickAction.Nothing);
        _numbers.Draws.ShouldBe(1);
    }

    [Fact]
    public async Task TickAsync_WithASingleWinner_AwardsTheWholePrizePoolBeforeTheAnnouncement()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedPrizeAsync("Glamour Set");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;

        await _runner.TickAsync();

        var winner = (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
        winner.BonusItems.ShouldBe(["Chaotic Mount", "Glamour Set"], ignoreOrder: true);
        (await _prizes.GetInPoolAsync()).ShouldBeEmpty();

        var awarded = await _prizes.GetByAwardedRoundKeyAsync(Key("2026-11-10"));
        awarded.Count.ShouldBe(2);
        awarded.ShouldAllBe(prize => prize.AwardedToDiscordId == 7001UL && prize.AwardedByDiscordId == null);

        // The announcement is built from the stored winner, so the post names the items.
        _publisher.Published.ShouldHaveSingleItem().Winners.ShouldHaveSingleItem().BonusItems.Length.ShouldBe(2);
    }

    [Fact]
    public async Task TickAsync_WithoutAWinner_LeavesThePrizePoolForTheNextRound()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedGuessAsync(7001UL, 17);
        _numbers.DefaultNumber = 50;

        await _runner.TickAsync();

        (await _prizes.GetInPoolAsync()).ShouldHaveSingleItem().Name.ShouldBe("Chaotic Mount");
    }

    [Fact]
    public async Task TickAsync_WithASharedWin_LeavesThePoolAndAsksTheAdminsToAssign()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedGuessAsync(7001UL, 50, "2026-11-01T10:00:00");
        await SeedGuessAsync(7002UL, 50, "2026-11-01T11:00:00");
        _numbers.DefaultNumber = 50;

        await _runner.TickAsync();

        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldAllBe(winner => winner.BonusItems.Length == 0);
        (await _prizes.GetInPoolAsync()).ShouldHaveSingleItem();
        _messages.Verify(messages => messages.PostInLogChannelAsync(
            It.Is<string>(text => text.Contains("2 winners") && text.Contains("assign", StringComparison.OrdinalIgnoreCase))),
            Times.Once);
    }

    [Fact]
    public async Task AwardPoolToWinnerAsync_RunAgainForTheSameSharedWin_PostsTheNoticeOnce()
    {
        // A draw that resumes after an interruption calls the award again; the admins hear about the shared win once.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedGuessAsync(7001UL, 50, "2026-11-01T10:00:00");
        await SeedGuessAsync(7002UL, 50, "2026-11-01T11:00:00");
        _numbers.DefaultNumber = 50;
        await _runner.TickAsync();

        await _awarder.AwardPoolToWinnerAsync(Key("2026-11-10"), null);

        _messages.Verify(messages => messages.PostInLogChannelAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task VoidAsync_ReturnsTheRoundsPrizeItemsToThePool()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPrizeAsync("Chaotic Mount");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        await _runner.TickAsync();

        var result = await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn");

        result.Message.ShouldContain("1 prize item(s) went back to the pool");
        (await _prizes.GetInPoolAsync()).ShouldHaveSingleItem().Name.ShouldBe("Chaotic Mount");

        // The winner leaves the live rows, so history, last five and payouts no longer show it; the round keeps it.
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeEmpty();
        (await _winners.GetLatestAsync(5)).ShouldBeEmpty();
        var archived = (await ReadRoundAsync("2026-11-10"))!.VoidedWinners.ShouldHaveSingleItem();
        archived.Winner.DiscordId.ShouldBe(7001UL);
        archived.Winner.BonusItems.ShouldBe(["Chaotic Mount"]);
    }

    [Fact]
    public async Task RescheduleAsync_ToAnEarlierDate_DrawsOnlyOnceThatWeek()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _time.Set(TestInstants.Utc("2026-11-08T12:00:00"));
        await _runner.RescheduleAsync(TestInstants.UtcTime("2026-11-09T19:00:00"), 9001UL, "2026-11-10");

        _time.Set(TestInstants.Utc("2026-11-09T19:00:00"));
        (await _runner.TickAsync()).Round!.RoundKey.ShouldBe(Key("2026-11-09"));

        // Between the moved draw and its old date, every "next round" already means the following week.
        (await _runner.GetStatusAsync()).NextRoundKey.ShouldBe(Key("2026-11-17"));

        // The regular Tuesday belongs to the round that already ran on Monday.
        _time.Set(TestInstants.Utc("2026-11-10T19:05:00"));
        (await _runner.TickAsync()).Action.ShouldBe(LotteryTickAction.Nothing);
        (await _runner.RunNowAsync(9001UL)).Disposition.ShouldBe(LotteryRunDisposition.AlreadyRun);
        _numbers.Draws.ShouldBe(1);

        // Next week runs normally and does not record the moved date as missed.
        _time.Set(TestInstants.Utc("2026-11-17T19:00:00"));
        (await _runner.TickAsync()).Round!.RoundKey.ShouldBe(Key("2026-11-17"));
        (await ReadRoundAsync("2026-11-10")).ShouldBeNull();
    }

    [Fact]
    public async Task RescheduleAsync_ToALaterDate_SkipAndRunNowActOnTheMovedRound()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _time.Set(TestInstants.Utc("2026-11-08T12:00:00"));
        await _runner.RescheduleAsync(TestInstants.UtcTime("2026-11-12T19:00:00"), 9001UL, "2026-11-10");

        _time.Set(TestInstants.Utc("2026-11-11T12:00:00"));
        (await _runner.GetStatusAsync()).NextRoundKey.ShouldBe(Key("2026-11-12"));
        (await _runner.SkipAsync(9001UL)).Round!.RoundKey.ShouldBe(Key("2026-11-12"));

        // The skipped round still owns its old date: running by hand cannot open a second round there.
        (await _runner.RunNowAsync(9001UL)).Disposition.ShouldNotBe(LotteryRunDisposition.Ran);
        (await ReadRoundAsync("2026-11-10")).ShouldBeNull();
    }

    [Fact]
    public async Task PreviewAsync_CalledAgain_PublishesAgain()
    {
        await SeedCompletedRoundAsync("2026-11-03");

        await _runner.PreviewAsync();
        await _runner.PreviewAsync();

        _publisher.Published.Count.ShouldBe(2);
    }

    [Fact]
    public async Task VoidAsync_ANoWinRound_TakesTheIncrementBackWithoutGoingBelowTheBase()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _numbers.DefaultNumber = 50;
        await _runner.TickAsync();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);

        await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "test");

        var reversal = await _ledger.GetByIdempotencyKeyAsync("2026-11-10:void:weekly_increment");
        reversal!.Amount.ShouldBe(-Increment);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
    }

    [Fact]
    public async Task VoidAsync_WhenThePotHasMovedOn_ClampsAtTheBasePot()
    {
        // The no-win round grew the pot to 2M; the next winning round spent it back down to the base.
        await SeedCompletedRoundAsync("2026-10-27");
        _numbers.DefaultNumber = 50;
        _time.Set(TestInstants.Utc("2026-11-03T19:05:00"));
        await _runner.TickAsync();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot + Increment);

        await SeedGuessAsync(7001UL, 50);
        _time.Set(TestInstants.Utc("2026-11-10T19:05:00"));
        await _runner.TickAsync();
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);

        // Reversing the +increment cannot take the pot below the base, so it is applied as zero.
        await _runner.VoidAsync(Key("2026-11-03"), 9001UL, "late correction");

        var reversal = await _ledger.GetByIdempotencyKeyAsync("2026-11-03:void:weekly_increment");
        reversal!.Amount.ShouldBe(0);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
    }

    [Fact]
    public async Task RescheduleAsync_MovesTheRoundKeyAndKeepsTheGuesses()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _time.Set(TestInstants.Utc("2026-11-05T12:00:00"));

        var result = await _runner.RescheduleAsync(TestInstants.UtcTime("2026-11-12T18:00:00"), 9001UL);

        result.Disposition.ShouldBe(LotteryRunDisposition.Rescheduled);
        (await _rounds.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldBeNull();
        var moved = await _rounds.GetByRoundKeyAsync(Key("2026-11-12"));
        moved.ShouldNotBeNull();
        moved!.ScheduledAt.ShouldBe(TestInstants.UtcTime("2026-11-12T18:00:00"));
        (await _guesses.GetAsync()).ShouldHaveSingleItem();

        // The moved round runs at its new instant.
        _time.Set(TestInstants.Utc("2026-11-12T18:05:00"));
        _numbers.DefaultNumber = 50;
        var tick = await _runner.TickAsync();
        tick.Action.ShouldBe(LotteryRunDisposition.Ran);
        (await ReadRoundAsync("2026-11-12"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task RunNowAsync_OnAVoidedDueRound_DrawsAgainWithAttemptScopedLedgerKeys()
    {
        // Spec §5.1 "Redo": a wrong round is voided (ledger reversed, post annotated) and a new round is run for the
        // same date — but only when the admin asks for it.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        (await _runner.RunNowAsync(9001UL)).Disposition.ShouldBe(LotteryRunDisposition.Ran);
        (await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn")).Disposition
            .ShouldBe(LotteryRunDisposition.Voided);

        // No silent re-draw: the scheduler leaves the voided date alone.
        (await _runner.TickAsync()).Action.ShouldBe(LotteryTickAction.Nothing);
        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Voided);

        // The completed round flushed its guesses; a member has already guessed for the next round. The re-run draws
        // a fresh number from the voided round's frozen entries and never sees that guess.
        await SeedGuessAsync(7002UL, 42);
        _numbers.DefaultNumber = 50;

        var rerun = await _runner.RunNowAsync(9001UL);

        rerun.Disposition.ShouldBe(LotteryRunDisposition.Ran);

        var round = await ReadRoundAsync("2026-11-10");
        round!.Status.ShouldBe(LotteryRoundStatus.Completed);
        round.Attempt.ShouldBe(1);
        round.WinningNumber.ShouldBe(50);
        // The voided attempt's audit trail stays next to the round it undid.
        round.VoidReason.ShouldBe("wrong number drawn");
        round.VoidedByDiscordId.ShouldBe(9001UL);

        // The winners are the fresh draw's rows from the frozen entries.
        var winners = await _winners.GetByRoundKeyAsync(Key("2026-11-10"));
        winners.ShouldHaveSingleItem();
        winners[0].DiscordId.ShouldBe(7001UL);
        winners[0].Guess.ShouldBe(50);
        (await _entries.GetByRoundKeyAsync(Key("2026-11-10"))).Select(entry => entry.DiscordId).ShouldBe([7001UL]);

        // Attempt 1 wrote its own ledger keys next to attempt 0's movements and their reversals.
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:payout")).ShouldNotBeNull();
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:reset")).ShouldNotBeNull();
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:void:payout")).ShouldNotBeNull();
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:void:reset")).ShouldNotBeNull();
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:payout:1")).ShouldNotBeNull();
        (await _ledger.GetByIdempotencyKeyAsync("2026-11-10:reset:1")).ShouldNotBeNull();

        // The ledger is balanced: the round's movements, reversals and re-run cancel out exactly.
        var entries = await _ledger.GetByRoundKeyAsync(Key("2026-11-10"));
        entries.Sum(entry => entry.Amount).ShouldBe(0);
        (await _pot.GetBalanceAsync(BasePot)).ShouldBe(BasePot);
    }

    [Fact]
    public async Task RunNowAsync_OnAVoidedDueRound_KeepsTheVoidedAttemptsWinnersOnTheRound()
    {
        // The spec keeps winners indefinitely: a re-run replaces the live rows, but the voided attempt's row, paid
        // already in the game, stays in the round's audit trail with its payout record.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _numbers.DefaultNumber = 50;
        await _runner.RunNowAsync(9001UL);

        var paid = (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem();
        await _winners.TrySetPayoutAsync(paid.Id, paid.RoundKey, LotteryPayoutStatus.Pending,
            LotteryPayoutStatus.Paid, 9001UL, DefaultNow.UtcDateTime, "traded in game", []);
        var voided = await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn");
        voided.Message.ShouldContain("Already marked paid: Member 7001");

        await _runner.RunNowAsync(9001UL);

        var round = await ReadRoundAsync("2026-11-10");
        var archived = round!.VoidedWinners.ShouldHaveSingleItem();
        archived.Attempt.ShouldBe(0);
        archived.Winner.DiscordId.ShouldBe(7001UL);
        archived.Winner.PayoutStatus.ShouldBe(LotteryPayoutStatus.Paid);
        archived.Winner.PayoutNote.ShouldBe("traded in game");

        // The live rows are the re-run's own, still to be paid.
        (await _winners.GetByRoundKeyAsync(Key("2026-11-10"))).ShouldHaveSingleItem().PayoutStatus
            .ShouldBe(LotteryPayoutStatus.Pending);
    }

    [Fact]
    public async Task TickAsync_Completing_RemovesOnlyTheExtraGuessesGrantedBeforeTheDraw()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedExtraGuessAtAsync(7001UL, "2026-11-08T12:00:00");
        await SeedExtraGuessAtAsync(7002UL, "2026-11-10T19:30:00");
        _numbers.DefaultNumber = 50;

        await _runner.TickAsync();

        // The round was scheduled for 19:00; the 19:30 grant is for the next round.
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem().DiscordId.ShouldBe(7002UL);
    }

    [Fact]
    public async Task RunNowAsync_DrawnDaysLate_RemovesTheExtraGuessesGrantedUpToTheActualDraw()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        // Scheduled for Tuesday 19:00 UTC but drawn on Thursday: Wednesday's grant could still be used for this round.
        await SeedExtraGuessAtAsync(7001UL, "2026-11-11T12:00:00");
        _time.Set(TestInstants.Utc("2026-11-12T19:00:00"));
        await SeedExtraGuessAtAsync(7002UL, "2026-11-12T19:30:00");
        _numbers.DefaultNumber = 50;

        await _runner.RunNowAsync(9001UL);

        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem().DiscordId.ShouldBe(7002UL);
    }

    [Fact]
    public async Task RunNowAsync_ReRunningAVoidedCompletedRound_KeepsTheNextRoundsExtraGuesses()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _numbers.DefaultNumber = 50;
        await _runner.RunNowAsync(9001UL);
        await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn");

        // Officers granted an extra guess for the next round after this one completed.
        await SeedExtraGuessAtAsync(7003UL, "2026-11-11T18:00:00");
        _time.Set(TestInstants.Utc("2026-11-12T19:00:00"));

        await _runner.RunNowAsync(9001UL);

        (await ReadRoundAsync("2026-11-10"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        (await _extraGuesses.GetAsync()).ShouldHaveSingleItem().DiscordId.ShouldBe(7003UL);
    }

    [Fact]
    public async Task RunNowAsync_WhenTheVoidedRoundIsNoLongerDue_RunsTheNextSlotAndLeavesTheVoidedDateAlone()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        _numbers.DefaultNumber = 50;
        await _runner.TickAsync();
        await _runner.VoidAsync(Key("2026-11-10"), 9001UL, "wrong number drawn");

        // A week later the voided date is no longer the due slot: "Run now" targets the new date, never the old void.
        _time.Set(TestInstants.Utc("2026-11-17T19:05:00"));
        _numbers.DefaultNumber = 42;

        var result = await _runner.RunNowAsync(9001UL);

        result.Disposition.ShouldBe(LotteryRunDisposition.Ran);
        var voided = await ReadRoundAsync("2026-11-10");
        voided!.Status.ShouldBe(LotteryRoundStatus.Voided);
        voided.Attempt.ShouldBe(0);
        (await ReadRoundAsync("2026-11-17"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
    }

    [Fact]
    public async Task TickAsync_AfterPromotingADryRunWeek_DoesNotReplayThatSlotLive()
    {
        // Spec §12 step 7: "the first live run is the next scheduled round". The dry run persists no round row, so the
        // marker it writes is what stops the previewed date from being drawn for real after DryRun=false.
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedGuessAsync(7001UL, 50);
        _settings.Settings = TestLotterySettings.Create(dryRun: true);
        _numbers.DefaultNumber = 50;
        _time.Set(TestInstants.Utc("2026-11-10T19:05:00"));

        (await _runner.TickAsync()).Action.ShouldBe(LotteryRunDisposition.DryRun);
        _settings.LastDryRunRoundKey.ShouldBe(Key("2026-11-10"));

        // Promote: the previewed date is treated as satisfied, so nothing is drawn live for it.
        _settings.Settings = TestLotterySettings.Create();
        (await _runner.TickAsync()).Action.ShouldBe(LotteryTickAction.Nothing);
        (await ReadRoundAsync("2026-11-10")).ShouldBeNull();

        // The next scheduled slot is the first live round.
        _time.Set(TestInstants.Utc("2026-11-17T19:05:00"));
        var next = await _runner.TickAsync();

        next.Action.ShouldBe(LotteryRunDisposition.Ran);
        (await ReadRoundAsync("2026-11-17"))!.Status.ShouldBe(LotteryRoundStatus.Completed);
        // The previewed date was never drawn: at most it is recorded as a skipped historical slot.
        (await ReadRoundAsync("2026-11-10"))?.Status.ShouldNotBe(LotteryRoundStatus.Completed);
    }

    #endregion

    #region Status

    [Fact]
    public async Task GetStatusAsync_OnALedgerWithoutTheManualSeed_ReturnsTheBasePotAndWritesNothing()
    {
        // Spec §6: "Opening pot (exactly one document at cutover; no auto set)". An unseeded deployment must stay
        // unseeded: the balance is the configured base pot and no ledger row appears behind the operator's back.
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();

        var pot = (await _runner.GetStatusAsync()).Pot;

        pot.ShouldBe(BasePot);
        (await _ledger.GetLatestAsync(10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task GetStatusAsync_ReportsThePotTheNextRunAndThePendingRound()
    {
        await SeedCompletedRoundAsync("2026-11-03");
        await SeedPotAsync();

        var status = await _runner.GetStatusAsync();

        status.Pot.ShouldBe(BasePot + Increment);
        status.LatestRound!.RoundKey.ShouldBe(Key("2026-11-03"));
        status.PendingRound.ShouldBeNull();
        status.NextRunAtUtc.ShouldBe(TestInstants.UtcTime("2026-11-17T19:00:00"));
        status.NextRoundKey.ShouldBe(Key("2026-11-17"));
        status.AutomationStatus.ShouldBe(LotteryAutomationStatus.LiveKind);
        status.IsDegraded.ShouldBeFalse();
    }

    #endregion

    #region Helpers

    private async Task SeedCompletedRoundAsync(string roundKey)
    {
        await CreateRoundAsync(roundKey, LotteryRoundStatus.Completed);
    }

    private async Task<LotteryRound> CreateRoundAsync(string roundKey, LotteryRoundStatus status, LotteryFailedStep? failedStep = null,
        int attempts = 0)
    {
        var round = new LotteryRound
        {
            RoundKey = Key(roundKey),
            ScheduledAt = TestInstants.UtcTime($"{roundKey}T19:00:00"),
            Status = status,
            FailedStep = failedStep,
            Attempts = attempts,
            RunAt = status == LotteryRoundStatus.Completed
                ? TestInstants.UtcTime($"{roundKey}T19:00:00")
                : null
        };

        await _rounds.CreateAsync(round);
        return round;
    }

    private async Task SeedPrizeAsync(string name)
    {
        await _prizes.CreateAsync(new LotteryPrize
        {
            Name = name,
            Status = LotteryPrizePoolStatus.InPool,
            AddedAt = DefaultNow.UtcDateTime
        });
    }

    private async Task SeedGuessAsync(ulong discordId, int number, string createdAtUtc = "2026-11-01T10:00:00")
    {
        // Upsert preserves DateCreated, which the draw uses to order winners for the rounding remainder.
        await _guesses.UpsertAsync(new LotteryGuess
        {
            DiscordId = discordId,
            Number = number,
            DateCreated = TestInstants.UtcTime(createdAtUtc)
        });
    }

    /// <summary>An extra guess from an FC event; the dry run must not flush it either (criterion 20).</summary>
    private async Task SeedExtraGuessAtAsync(ulong discordId, string createdAtUtc)
    {
        await _extraGuessCollection.InsertOneAsync(new ExtraLotteryGuess
        {
            DiscordId = discordId,
            Reason = "test event award",
            DateCreated = TestInstants.UtcTime(createdAtUtc)
        });
    }

    private async Task SeedExtraGuessAsync(ulong discordId)
    {
        await _extraGuesses.CreateAsync(new ExtraLotteryGuess
        {
            DiscordId = discordId,
            Reason = "test event award",
            DateCreated = TestInstants.UtcTime("2026-11-01T10:00:00")
        });
    }

    /// <summary>A winner row as the manual cutover seed inserts it (§6 "Manual seed shapes").</summary>
    private async Task SeedHistoricalWinnerAsync()
    {
        await _winners.CreateAsync(new LotteryWinner
        {
            RoundKey = Key("2026-07-21"),
            DiscordId = null,
            DisplayName = "Historical Winner",
            Guess = 56,
            GilPrize = 80_000_000,
            BonusItems = ["Chaotic Mount"],
            PayoutStatus = LotteryPayoutStatus.Paid,
            PayoutNote = "historical record",
            DateCreated = TestInstants.UtcTime("2026-07-21T18:00:00")
        });
    }

    private async Task<LotteryRound?> ReadRoundAsync(string roundKey)
    {
        return await _rounds.GetByRoundKeyAsync(Key(roundKey));
    }

    private async Task AssertLedgerAsync(string roundKey, long expectedFirstAmount, LotteryPotLedgerType[] expectedTypes)
    {
        var entries = await _ledger.GetByRoundKeyAsync(Key(roundKey));
        entries.Select(entry => entry.Type).ShouldBe(expectedTypes);
        entries[0].Amount.ShouldBe(expectedFirstAmount);
        entries.ShouldAllBe(entry => entry.IdempotencyKey.StartsWith(roundKey));
    }

    private async Task SeedPotAsync()
    {
        await _pot.AppendAsync(null, LotteryPotLedgerType.WeeklyIncrement, Increment, BasePot + Increment,
            "seed", null, "test:seed-increment");
    }

    #endregion
}
