using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery.Interfaces;

/// <summary>
///     A pot movement decided against a known balance: the signed amount, the audit reason and, for a
///     <see cref="LotteryPotLedgerType.Custom" /> entry, the type name the admin gave it.
/// </summary>
public readonly record struct LotteryPotChange(long Amount, string Reason, string? CustomType = null);

/// <summary>
///     Reads and appends the append-only pot ledger (spec §5.4, #98). The pot is always derived from the newest
///     <c>BalanceAfter</c>; there is no stored running total. Every append carries a deterministic idempotency key, so
///     a retried draw resumes rather than double-charging the pot.
/// </summary>
public interface ILotteryPotLedgerService
{
    /// <summary>
    ///     The current pot: the newest entry's balance, or the base pot when the ledger is empty. Never writes — spec §6
    ///     "Opening pot (exactly one document at cutover; no auto set)": the opening balance is a manual seed, so an
    ///     unseeded deployment starts at the configured base pot until the first ledger write.
    /// </summary>
    Task<long> GetBalanceAsync(long basePot, CancellationToken cancellationToken = default);

    /// <summary>The entry stored under an idempotency key, or <c>null</c>.</summary>
    Task<LotteryPotLedgerEntry?> FindAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>The round's ledger entries in creation order; the void reversal reads them.</summary>
    Task<List<LotteryPotLedgerEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     Appends an entry unless its idempotency key is already present, in which case the stored entry is returned
    ///     and nothing is written. The <paramref name="amount" /> and <paramref name="balanceAfter" /> are stored as
    ///     given — for a stated balance such as an opening entry. A movement relative to the current pot must use the
    ///     overload that computes the amount from the balance, or a concurrent change can be lost.
    /// </summary>
    Task<LotteryPotLedgerEntry> AppendAsync(LotteryRoundKey? roundKey, LotteryPotLedgerType type, long amount, long balanceAfter,
        string reason, ulong? actorDiscordId, string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Appends a movement on top of the current pot without a lost update: <paramref name="changeForBalance" />
    ///     receives the balance the entry is chained onto (the base pot on an empty ledger) and returns the signed
    ///     amount and the reason; <c>BalanceAfter</c> is that balance plus the amount. If another writer moves the pot
    ///     first, the function is called again with the new balance. An existing idempotency key returns the stored
    ///     entry.
    /// </summary>
    Task<LotteryPotLedgerEntry> AppendAsync(LotteryRoundKey? roundKey, LotteryPotLedgerType type,
        Func<long, LotteryPotChange> changeForBalance, long basePot, ulong? actorDiscordId, string idempotencyKey,
        CancellationToken cancellationToken = default);
}
