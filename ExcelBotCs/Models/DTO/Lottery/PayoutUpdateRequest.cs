namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One <c>PATCH /api/lottery/admin/winners/{roundKey}/{winnerId}/payout</c> body: the new state (<c>pending</c>,
///     <c>paid</c> or <c>forfeited</c>) and an optional note that is stored next to the actor and the time.
/// </summary>
public sealed record PayoutUpdateRequest(string Status, string? Note);
