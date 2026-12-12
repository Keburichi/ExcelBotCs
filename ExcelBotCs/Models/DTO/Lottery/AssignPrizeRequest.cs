namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One <c>POST /api/lottery/admin/prizes/{id}/assign</c> body: the round and the winner row to link it to.</summary>
public sealed record AssignPrizeRequest(string RoundKey, string WinnerId);
