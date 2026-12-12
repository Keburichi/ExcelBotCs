using ExcelBotCs.Database;
using ExcelBotCs.Models.Database;
using ExcelBotCs.Utilities;
using MongoDB.Bson.Serialization.Attributes;

namespace ExcelBotCs.Modules.Lottery;

public class LotteryRound : BaseEntity
{
    /// <summary>
    ///     The round's scheduled run date in the run timezone (Europe/Berlin by default), formatted
    ///     <c>YYYY-MM-DD</c>. Unique and used as the foreign key by every other lottery collection.
    /// </summary>
    public LotteryRoundKey RoundKey { get; set; }

    /// <summary>
    ///     The round keys this round had before it was rescheduled. It still owns those dates, so the scheduler never
    ///     draws a second round for a slot that moved.
    /// </summary>
    public List<LotteryRoundKey> MovedFromRoundKeys { get; set; } = [];

    public DateTime ScheduledAt { get; set; }
    public DateTime? RunAt { get; set; }
    [BsonSerializer(typeof(WireValueEnumSerializer<LotteryRoundStatus>))]
    public LotteryRoundStatus Status { get; set; } = LotteryRoundStatus.Scheduled;

    /// <summary>Set when a run fails.</summary>
    [BsonSerializer(typeof(NullableWireValueEnumSerializer<LotteryFailedStep>))]
    public LotteryFailedStep? FailedStep { get; set; }

    /// <summary>Consecutive failures of the current step; reset when the step succeeds or an admin reopens the round.</summary>
    public int Attempts { get; set; }

    /// <summary>
    ///     How many times this round key has been drawn: 0 for the first run, incremented when an admin re-runs a voided
    ///     round (§5.1 "Redo"). Ledger idempotency keys are attempt-scoped, so a re-run writes fresh movements instead of
    ///     colliding with the voided attempt's keys. Not to be confused with <see cref="Attempts" />, the retry count.
    /// </summary>
    public int Attempt { get; set; }

    public DateTime? NextRetryAt { get; set; }
    public string? LastError { get; set; }

    /// <summary>
    ///     The end of the announcement retry window (the draw instant plus one hour, per §5.10). An admin retry
    ///     re-arms it; the scheduler marks the round failed when it passes without a successful post.
    /// </summary>
    public DateTime? RetryUntil { get; set; }

    /// <summary>
    ///     When the draw froze the guess set; <c>null</c> until every live guess has been copied into
    ///     <c>lottery_entries</c>. From then on the entries are the round's guess set: a retry or a re-run after a void
    ///     draws from them and never reads the live guesses again, which may already belong to the next round. Extra
    ///     guesses granted later are for the next round too, so the cleanup keeps them.
    /// </summary>
    public DateTime? EntriesFrozenAt { get; set; }

    public int? WinningNumber { get; set; }
    public long? PotBefore { get; set; }
    public long? PotAfter { get; set; }
    public string? AnnouncementMessageId { get; set; }

    /// <summary>Set while the announcement is being posted; the reconciliation marker.</summary>
    public DateTime? PostingStartedAt { get; set; }

    public DateTime? ClaimedAt { get; set; }
    public string? ClaimOwner { get; set; }

    /// <summary>Why the round was voided, kept next to the actor and the time for the admin audit view.</summary>
    public string? VoidReason { get; set; }

    public DateTime? VoidedAt { get; set; }
    public ulong? VoidedByDiscordId { get; set; }

    /// <summary>The winner rows of voided attempts, archived when the round is voided (spec: winners are kept).</summary>
    public List<LotteryVoidedWinner> VoidedWinners { get; set; } = [];
}
