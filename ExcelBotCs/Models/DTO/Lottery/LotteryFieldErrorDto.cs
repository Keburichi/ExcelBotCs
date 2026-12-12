namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One rejected form field; <see cref="Field" /> is the DTO property name the editor binds to, so the page can
///     highlight the input without mapping prose back to a control.
/// </summary>
public sealed record LotteryFieldErrorDto(string Field, string Message);
