namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The opt-in list and the two counts: everyone opted in, and the audience the reminder would actually ping.</summary>
public sealed record LotteryOptInsResponse(
    IReadOnlyList<ReminderOptInDto> Items,
    int OptedIn,
    int Eligible);
