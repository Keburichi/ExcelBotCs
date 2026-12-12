namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The pot after a correction: the new balance, what was actually applied (a correction that would cross the
///     1,000,000 Gil floor is clamped, §5.4), the ledger entry, and whether an idempotency key replayed a stored entry.
/// </summary>
public sealed record PotCorrectionResponse(
    bool Success,
    bool Replayed,
    long Balance,
    long RequestedAmount,
    long AppliedAmount,
    LotteryLedgerEntryDto? Entry,
    IReadOnlyList<LotteryFieldErrorDto> Errors);
