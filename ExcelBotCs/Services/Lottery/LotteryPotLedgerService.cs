using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery;

public class LotteryPotLedgerService : ILotteryPotLedgerService
{
    private readonly ILotteryPotLedgerRepository _ledger;
    private readonly ILogger<LotteryPotLedgerService> _logger;

    public LotteryPotLedgerService(ILotteryPotLedgerRepository ledger, ILogger<LotteryPotLedgerService> logger)
    {
        _ledger = ledger;
        _logger = logger;
    }

    /// <summary>
    ///     The pot is the newest <c>BalanceAfter</c>, or the configured base pot on a ledger with no entries. It never
    ///     writes an opening entry: the cutover seed is manual (§6 "no auto set"), so a forgotten seed surfaces as the
    ///     base pot instead of silently becoming a seeded one.
    /// </summary>
    public async Task<long> GetBalanceAsync(long basePot, CancellationToken cancellationToken = default)
    {
        var head = await _ledger.GetHeadAsync();
        return head?.BalanceAfter ?? basePot;
    }

    public async Task<LotteryPotLedgerEntry?> FindAsync(string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _ledger.GetByIdempotencyKeyAsync(idempotencyKey);
    }

    public async Task<List<LotteryPotLedgerEntry>> GetByRoundKeyAsync(LotteryRoundKey roundKey,
        CancellationToken cancellationToken = default)
    {
        return await _ledger.GetByRoundKeyAsync(roundKey);
    }

    public Task<LotteryPotLedgerEntry> AppendAsync(LotteryRoundKey? roundKey, LotteryPotLedgerType type, long amount,
        long balanceAfter, string reason, ulong? actorDiscordId, string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        // The caller states the balance (the opening balance, a seed), so it is recorded exactly as given. It still takes
        // the next sequence, so later appends chain onto it.
        return AppendChainedAsync(roundKey, type, actorDiscordId, idempotencyKey, balanceAfter - amount,
            (entry, _) =>
            {
                entry.Amount = amount;
                entry.BalanceAfter = balanceAfter;
                entry.Reason = reason;
            });
    }

    public Task<LotteryPotLedgerEntry> AppendAsync(LotteryRoundKey? roundKey, LotteryPotLedgerType type,
        Func<long, LotteryPotChange> changeForBalance, long basePot, ulong? actorDiscordId, string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return AppendChainedAsync(roundKey, type, actorDiscordId, idempotencyKey, basePot, (entry, balance) =>
        {
            var change = changeForBalance(balance);
            entry.Amount = change.Amount;
            entry.BalanceAfter = balance + change.Amount;
            entry.Reason = change.Reason;
            entry.CustomType = change.CustomType;
        });
    }

    private async Task<LotteryPotLedgerEntry> AppendChainedAsync(LotteryRoundKey? roundKey, LotteryPotLedgerType type,
        ulong? actorDiscordId, string idempotencyKey, long emptyLedgerBalance,
        Action<LotteryPotLedgerEntry, long> applyBalance)
    {
        var entry = new LotteryPotLedgerEntry
        {
            RoundKey = roundKey,
            Type = type,
            ActorDiscordId = actorDiscordId,
            IdempotencyKey = idempotencyKey
        };

        // The unique IdempotencyKey index is the guarantee that the pot moved exactly once; the unique Sequence index is
        // the guarantee that no two entries computed their balance from the same head.
        var stored = await _ledger.AppendChainedAsync(entry, applyBalance, emptyLedgerBalance);
        if (!ReferenceEquals(stored, entry))
            _logger.LogInformation("Pot ledger entry {IdempotencyKey} already existed; reusing the stored entry",
                idempotencyKey);

        return stored;
    }
}
