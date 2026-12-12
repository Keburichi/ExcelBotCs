namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     A typed, user-facing failure of the lottery API; the page shows <see cref="Message" /> and branches on
///     <see cref="Error" />.
/// </summary>
public sealed record LotteryErrorResponse(string Error, string Message);
