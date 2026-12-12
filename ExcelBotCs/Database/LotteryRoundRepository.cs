using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public class LotteryRoundRepository : BaseRepository<LotteryRound>, ILotteryRoundRepository
{
    public LotteryRoundRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions)
        : base(mongoClient, databaseOptions)
    {
    }

    protected override string GetCollectionName()
    {
        return "lottery_rounds";
    }

    private static readonly LotteryRoundStatus[] BlockingStatuses =
    [
        LotteryRoundStatus.Drawing, LotteryRoundStatus.Drawn, LotteryRoundStatus.Announced,
        LotteryRoundStatus.Failed
    ];

    private static readonly LotteryRoundStatus[] VoidableStatuses =
    [
        LotteryRoundStatus.Drawing, LotteryRoundStatus.Drawn, LotteryRoundStatus.Announced,
        LotteryRoundStatus.Completed, LotteryRoundStatus.Failed
    ];

    private static readonly LotteryRoundStatus[] FailableStatuses =
    [
        LotteryRoundStatus.Drawing, LotteryRoundStatus.Drawn, LotteryRoundStatus.Announced,
        LotteryRoundStatus.Scheduled
    ];

    protected override IReadOnlyList<CreateIndexModel<LotteryRound>> GetIndexModels()
    {
        return
        [
            Index("ux_lottery_rounds_RoundKey", Ascending(r => r.RoundKey), unique: true),
            Index("ix_lottery_rounds_ScheduledAt", Ascending(r => r.ScheduledAt)),
            // Every status read is "rounds in this state, newest (or next) by schedule" — the blocking-round check runs
            // on each scheduler tick. Equality first, sort second, so the index answers both without an in-memory sort.
            Index("ix_lottery_rounds_Status_ScheduledAt",
                Combine(Ascending(r => r.Status), Descending(r => r.ScheduledAt)))
        ];
    }

    /// <summary><c>ix_lottery_rounds_Status</c> is a prefix of <c>ix_lottery_rounds_Status_ScheduledAt</c>.</summary>
    protected override IReadOnlyList<string> GetObsoleteIndexNames()
    {
        return ["ix_lottery_rounds_Status"];
    }

    public async Task<LotteryRound?> GetByRoundKeyAsync(LotteryRoundKey roundKey)
    {
        return await Collection.Find(r => r.RoundKey == roundKey).FirstOrDefaultAsync();
    }

    public async Task<List<LotteryRound>> GetByStatusAsync(LotteryRoundStatus status)
    {
        return await Collection.Find(r => r.Status == status)
            .SortByDescending(r => r.ScheduledAt)
            .ToListAsync();
    }

    public async Task<List<LotteryRound>> GetLatestAsync(int limit)
    {
        return await Collection.Find(_ => true)
            .SortByDescending(r => r.ScheduledAt)
            .Limit(limit)
            .ToListAsync();
    }

    public async Task<LotteryRound?> GetNewestBlockingAsync()
    {
        return await Collection.Find(r => BlockingStatuses.Contains(r.Status))
            .SortByDescending(r => r.ScheduledAt)
            .FirstOrDefaultAsync();
    }

    public async Task<LotteryRound?> GetNewestScheduledDueAsync(DateTime nowUtc)
    {
        return await Collection.Find(r => r.Status == LotteryRoundStatus.Scheduled && r.ScheduledAt <= nowUtc)
            .SortByDescending(r => r.ScheduledAt)
            .FirstOrDefaultAsync();
    }

    public async Task<LotteryRound?> GetNextScheduledAsync(DateTime nowUtc)
    {
        return await Collection.Find(r => r.Status == LotteryRoundStatus.Scheduled && r.ScheduledAt > nowUtc)
            .SortBy(r => r.ScheduledAt)
            .FirstOrDefaultAsync();
    }

    public async Task<LotteryRound?> GetBySlotAsync(LotteryRoundKey roundKey)
    {
        return await GetByRoundKeyAsync(roundKey) ?? await Collection
            .Find(r => r.MovedFromRoundKeys.Contains(roundKey))
            .SortByDescending(r => r.ScheduledAt)
            .FirstOrDefaultAsync();
    }

    public async Task<LotteryRound> EnsureScheduledAsync(LotteryRoundKey roundKey, DateTime scheduledAtUtc)
    {
        var now = DateTime.UtcNow;
        var update = Update
            .SetOnInsert(r => r.RoundKey, roundKey)
            .SetOnInsert(r => r.ScheduledAt, scheduledAtUtc)
            .SetOnInsert(r => r.Status, LotteryRoundStatus.Scheduled)
            .SetOnInsert(r => r.DateCreated, now)
            .SetOnInsert(r => r.DateModified, now);

        // A lost race means another caller created the round first; its document is the winner either way.
        await UpsertIgnoringDuplicateAsync(ByKey(roundKey), update);

        var round = await GetByRoundKeyAsync(roundKey);
        return round ?? throw new InvalidOperationException($"Round {roundKey} could not be created or read.");
    }

    public async Task<LotteryRound?> TryClaimForDrawAsync(LotteryRoundKey roundKey, string claimOwner, DateTime nowUtc,
        bool fromFailed, bool ignoreRetry = false)
    {
        // A fresh scheduled round is always claimable. An interrupted drawing round is only claimable when its claim
        // cannot still be live: another process owns it (a restart), the claim has gone stale, or the previous attempt
        // registered its retry and that instant has come. This is what makes two parallel "run now" calls end with
        // exactly one draw instead of two.
        var claimable = Filter.Eq(r => r.Status, LotteryRoundStatus.Scheduled);

        if (ignoreRetry)
        {
            claimable |= Filter.Eq(r => r.Status, LotteryRoundStatus.Drawing);
        }
        else
        {
            var staleBefore = nowUtc - LotteryRetryPolicy.ClaimTimeout;
            var drawingIsFree = Filter.Ne(r => r.ClaimOwner, claimOwner) |
                                Filter.Lte(r => r.ClaimedAt, staleBefore) |
                                (Filter.Ne(r => r.NextRetryAt, null) & Filter.Lte(r => r.NextRetryAt, nowUtc));

            claimable |= Filter.Eq(r => r.Status, LotteryRoundStatus.Drawing) & drawingIsFree;
        }

        if (fromFailed)
            claimable |= Filter.Eq(r => r.Status, LotteryRoundStatus.Failed) &
                         Filter.Eq(r => r.FailedStep, LotteryFailedStep.Draw);

        var update = Update
            .Set(r => r.Status, LotteryRoundStatus.Drawing)
            .Set(r => r.ClaimedAt, nowUtc)
            .Set(r => r.ClaimOwner, claimOwner)
            .Set(r => r.DateModified, nowUtc);

        // ReturnDocument.Before makes the claim result a report of what was claimed, so the caller can tell
        // "already running" and "already run" apart from "claimed by me just now".
        return await Collection.FindOneAndUpdateAsync(ByKey(roundKey) & claimable, update,
            new FindOneAndUpdateOptions<LotteryRound> { ReturnDocument = ReturnDocument.Before });
    }

    public Task<LotteryRound?> TrySetWinningNumberAsync(LotteryRoundKey roundKey, int winningNumber, DateTime runAtUtc,
        long potBefore)
    {
        return TryUpdateAndGetAsync(ByKey(roundKey) & Filter.Eq(r => r.WinningNumber, null), Update
            .Set(r => r.WinningNumber, winningNumber)
            .Set(r => r.RunAt, runAtUtc)
            .Set(r => r.PotBefore, potBefore)
            .Set(r => r.Status, LotteryRoundStatus.Drawing)
            .Set(r => r.DateModified, runAtUtc));
    }

    public Task<LotteryRound?> TryMarkDrawnAsync(LotteryRoundKey roundKey, long potAfter, DateTime retryUntilUtc)
    {
        return TransitionAsync(roundKey, LotteryRoundStatus.Drawing, ClearFailure(Update
            .Set(r => r.Status, LotteryRoundStatus.Drawn)
            .Set(r => r.PotAfter, potAfter)
            .Set(r => r.RetryUntil, retryUntilUtc)));
    }

    public Task<LotteryRound?> TryMarkAnnouncedAsync(LotteryRoundKey roundKey, string? announcementMessageId)
    {
        return TransitionAsync(roundKey, LotteryRoundStatus.Drawn, ClearFailure(Update
            .Set(r => r.Status, LotteryRoundStatus.Announced)
            .Set(r => r.AnnouncementMessageId, announcementMessageId)));
    }

    public Task<LotteryRound?> TryMarkCompletedAsync(LotteryRoundKey roundKey)
    {
        return TransitionAsync(roundKey, LotteryRoundStatus.Announced,
            ClearFailure(Update.Set(r => r.Status, LotteryRoundStatus.Completed)));
    }

    public Task<LotteryRound?> TryStartPostingAsync(LotteryRoundKey roundKey, DateTime nowUtc)
    {
        return TryUpdateAndGetAsync(
            ByKey(roundKey) & Filter.Eq(r => r.Status, LotteryRoundStatus.Drawn) &
            Filter.Eq(r => r.PostingStartedAt, null),
            Update.Set(r => r.PostingStartedAt, nowUtc).Set(r => r.DateModified, nowUtc));
    }

    public Task<LotteryRound?> RegisterFailureAsync(LotteryRoundKey roundKey, LotteryFailedStep failedStep, LotteryRoundStatus status, int attempts,
        string error, DateTime? nextRetryAtUtc, DateTime? retryUntilUtc)
    {
        return TryUpdateAndGetAsync(ByKey(roundKey) & Filter.In(r => r.Status, FailableStatuses), Update
            .Set(r => r.FailedStep, (LotteryFailedStep?)failedStep)
            .Set(r => r.Status, status)
            .Set(r => r.Attempts, attempts)
            .Set(r => r.LastError, Truncate(error))
            .Set(r => r.NextRetryAt, nextRetryAtUtc)
            .Set(r => r.RetryUntil, retryUntilUtc)
            .Set(r => r.DateModified, DateTime.UtcNow));
    }

    public Task<LotteryRound?> TryReopenFailedAsync(LotteryRoundKey roundKey, LotteryFailedStep failedStep, LotteryRoundStatus newStatus,
        DateTime? retryUntilUtc)
    {
        return TryUpdateAndGetAsync(
            ByKey(roundKey) & Filter.Eq(r => r.Status, LotteryRoundStatus.Failed) &
            Filter.Eq(r => r.FailedStep, (LotteryFailedStep?)failedStep),
            ClearFailure(ClearClaim(Update
                .Set(r => r.Status, newStatus)
                .Set(r => r.RetryUntil, retryUntilUtc))));
    }

    public Task<LotteryRound?> TryMarkSkippedAsync(LotteryRoundKey roundKey)
    {
        return TransitionAsync(roundKey, LotteryRoundStatus.Scheduled,
            Update.Set(r => r.Status, LotteryRoundStatus.Skipped));
    }

    public Task<LotteryRound?> TryMarkVoidedAsync(LotteryRoundKey roundKey, string reason, ulong? actorDiscordId,
        DateTime nowUtc)
    {
        return TryUpdateAndGetAsync(ByKey(roundKey) & Filter.In(r => r.Status, VoidableStatuses), Update
            .Set(r => r.Status, LotteryRoundStatus.Voided)
            .Set(r => r.VoidReason, Truncate(reason))
            .Set(r => r.VoidedAt, nowUtc)
            .Set(r => r.VoidedByDiscordId, actorDiscordId)
            .Set(r => r.FailedStep, null)
            .Set(r => r.NextRetryAt, null)
            .Set(r => r.DateModified, nowUtc));
    }

    public async Task MarkEntriesFrozenAsync(LotteryRoundKey roundKey)
    {
        await Collection.UpdateOneAsync(ByKey(roundKey), Update.Set(r => r.EntriesFrozen, true));
    }

    public async Task ArchiveVoidedWinnersAsync(LotteryRoundKey roundKey, int attempt,
        IReadOnlyCollection<LotteryWinner> winners)
    {
        if (winners.Count == 0) return;

        var archived = winners.Select(winner => new LotteryVoidedWinner { Attempt = attempt, Winner = winner });
        await Collection.UpdateOneAsync(ByKey(roundKey),
            Update.AddToSetEach(r => r.VoidedWinners, archived).Set(r => r.DateModified, DateTime.UtcNow));
    }

    public Task<LotteryRound?> TryReopenVoidedAsync(LotteryRoundKey roundKey, DateTime nowUtc, bool keepEntries)
    {
        // The result of the voided attempt is cleared and the attempt number bumped, so the fresh draw computes a new
        // number, a new pot and attempt-scoped ledger keys. The void reason/actor/time stay: the date's history keeps
        // the audit of what was undone.
        return TransitionAsync(roundKey, LotteryRoundStatus.Voided, ClearFailure(ClearClaim(Update
            .Set(r => r.Status, LotteryRoundStatus.Scheduled)
            .Set(r => r.EntriesFrozen, keepEntries)
            .Set(r => r.WinningNumber, null)
            .Set(r => r.PotBefore, null)
            .Set(r => r.PotAfter, null)
            .Set(r => r.AnnouncementMessageId, null)
            .Set(r => r.PostingStartedAt, null)
            .Set(r => r.RetryUntil, null)
            .Inc(r => r.Attempt, 1))), nowUtc);
    }

    public async Task<LotteryRound?> TryRescheduleAsync(LotteryRoundKey currentRoundKey, LotteryRoundKey newRoundKey,
        DateTime scheduledAtUtc)
    {
        var update = Update
            .Set(r => r.RoundKey, newRoundKey)
            .Set(r => r.ScheduledAt, scheduledAtUtc);
        if (newRoundKey != currentRoundKey) update = update.AddToSet(r => r.MovedFromRoundKeys, currentRoundKey);

        try
        {
            return await TransitionAsync(currentRoundKey, LotteryRoundStatus.Scheduled, update);
        }
        catch (MongoCommandException exception) when (MongoDuplicateKey.IsDuplicate(exception))
        {
            // A round already exists on the target date; the unique RoundKey index rejected the move.
            return null;
        }
    }

    public async Task<bool> ImportCompletedRoundAsync(LotteryRoundKey roundKey, DateTime runAtUtc, int winningNumber)
    {
        var now = DateTime.UtcNow;
        var update = Update
            .Set(r => r.RunAt, runAtUtc)
            .Set(r => r.Status, LotteryRoundStatus.Completed)
            .Set(r => r.WinningNumber, winningNumber)
            .SetOnInsert(r => r.RoundKey, roundKey)
            .SetOnInsert(r => r.ScheduledAt, runAtUtc)
            .SetOnInsert(r => r.DateCreated, now)
            .SetOnInsert(r => r.DateModified, now);

        var result = await Collection.UpdateOneAsync(ByKey(roundKey), update, new UpdateOptions { IsUpsert = true });
        return result.UpsertedId != null;
    }

    private static FilterDefinition<LotteryRound> ByKey(LotteryRoundKey roundKey)
    {
        return Filter.Eq(r => r.RoundKey, roundKey);
    }

    /// <summary>A transition valid only from <paramref name="fromStatus" />; stamps <c>DateModified</c>.</summary>
    private Task<LotteryRound?> TransitionAsync(LotteryRoundKey roundKey, LotteryRoundStatus fromStatus,
        UpdateDefinition<LotteryRound> update, DateTime? nowUtc = null)
    {
        return TryUpdateAndGetAsync(ByKey(roundKey) & Filter.Eq(r => r.Status, fromStatus),
            update.Set(r => r.DateModified, nowUtc ?? DateTime.UtcNow));
    }

    /// <summary>A step succeeded (or an admin reopened it): the failure bookkeeping of the previous attempt goes.</summary>
    private static UpdateDefinition<LotteryRound> ClearFailure(UpdateDefinition<LotteryRound> update)
    {
        return update
            .Set(r => r.FailedStep, null)
            .Set(r => r.Attempts, 0)
            .Set(r => r.NextRetryAt, null)
            .Set(r => r.LastError, null);
    }

    private static UpdateDefinition<LotteryRound> ClearClaim(UpdateDefinition<LotteryRound> update)
    {
        return update.Set(r => r.ClaimedAt, null).Set(r => r.ClaimOwner, null);
    }

    /// <summary>
    ///     Bounds <c>LastError</c>/<c>VoidReason</c>: a Discord or driver exception message can be very long, and the
    ///     admin view and the alert only need the cause.
    /// </summary>
    private static string Truncate(string value, int maxLength = 2_000)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
