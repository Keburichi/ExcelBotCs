namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One <c>POST /api/lottery/admin/prizes</c> body: the item's name, which is its only editable field.</summary>
public sealed record CreatePrizeRequest(string Name);
