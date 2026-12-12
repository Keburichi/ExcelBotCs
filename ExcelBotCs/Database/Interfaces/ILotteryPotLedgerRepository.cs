using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Database.Interfaces;

/// <summary>
///     A position in the admin ledger table: the previous page's last entry. Ordering is creation instant then id,
///     newest first, so the id is the tie-breaker for two entries written in the same tick.
/// </summary>
public sealed record LotteryLedgerPageAnchor(DateTime DateCreatedUtc, string Id)
{
    /// <summary>Whether a decoded anchor names a position the ledger order can serve.</summary>
    public bool IsUsable() => DateCreatedUtc.Kind == DateTimeKind.Utc && KeysetCursor.IsDocumentId(Id);

    public static LotteryLedgerPageAnchor Of(LotteryPotLedgerEntry entry) => new(entry.DateCreated, entry.Id);
}

public interface ILotteryPotLedgerRepository : IBaseRepository<LotteryPotLedgerEntry>, IIndexedRepository
{
    Task<List<LotteryPotLedgerEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey);

    /// <summary>The newest ledger entries, newest first.</summary>
    Task<List<LotteryPotLedgerEntry>> GetLatestAsync(int limit);

    Task<LotteryPotLedgerEntry?> GetByIdempotencyKeyAsync(string idempotencyKey);

    /// <summary>
    ///     The entry the current pot is read from: the highest <c>Sequence</c>, or — while no entry has one — the newest
    ///     entry by creation order (the hand-inserted opening balance). <c>null</c> on an empty ledger.
    /// </summary>
    Task<LotteryPotLedgerEntry?> GetHeadAsync();

    /// <summary>
    ///     Appends <paramref name="entry" /> on top of the current head without a transaction.
    ///     <paramref name="applyBalance" /> receives the entry and the head's balance (or
    ///     <paramref name="emptyLedgerBalance" /> on an empty ledger) and sets <c>Amount</c>, <c>BalanceAfter</c> and
    ///     anything else that depends on the balance, such as <c>Reason</c>; the entry then takes the next
    ///     <c>Sequence</c>. When a concurrent writer took that sequence first the unique index rejects the insert, and the
    ///     head is re-read and <paramref name="applyBalance" /> called again. An entry whose idempotency key already
    ///     exists is returned instead of written.
    /// </summary>
    Task<LotteryPotLedgerEntry> AppendChainedAsync(LotteryPotLedgerEntry entry,
        Action<LotteryPotLedgerEntry, long> applyBalance, long emptyLedgerBalance);

    /// <summary>
    ///     One page of the admin ledger, newest first. <paramref name="after" /> is the previous page's last entry, or
    ///     <c>null</c> for the first page; the filter and the sort agree exactly, so no entry is repeated or skipped.
    /// </summary>
    Task<List<LotteryPotLedgerEntry>> GetPageAsync(LotteryLedgerPageAnchor? after, int limit);
}
