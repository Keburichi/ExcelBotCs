namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One <c>POST /api/lottery/admin/pot</c> body (spec §8): a correction (spec §5.4): a positive <see cref="Amount" /> moved by
///     <see cref="Direction" /> (<c>increase</c> or <c>decrease</c>), a reason that goes in the ledger, and an optional
///     idempotency key so a double submit of the same form cannot move the pot twice. <see cref="Type" /> is
///     <c>correction</c> (the default), <c>riddle</c>, <c>donation</c> or <c>custom</c>; a custom entry is named by
///     <see cref="CustomType" />, so a new kind of top-up needs no release.
/// </summary>
public sealed record PotCorrectionRequest(
    long Amount,
    string Reason,
    string Direction,
    string? IdempotencyKey,
    string? Type = null,
    string? CustomType = null);
