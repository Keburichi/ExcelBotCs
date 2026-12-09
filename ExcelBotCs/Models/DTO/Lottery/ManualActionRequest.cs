namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The body of a manual round action: <c>run</c>, <c>skip</c>, <c>void</c>, <c>retry</c> and <c>dry-run</c>. The
///     reason is required for a void (the ledger reversal and the round annotation are audited with it) and optional
///     for a skip; the round key is optional everywhere and defaults to the round the action naturally targets.
/// </summary>
public sealed record ManualActionRequest(string? Reason, string? RoundKey);
