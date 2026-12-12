namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The result of a settings save: accepted (with or without a change) or rejected field by field.</summary>
public sealed record LotterySettingsSaveResponse(
    bool Success,
    bool Changed,
    LotterySettingsDto? Settings,
    IReadOnlyList<LotteryFieldErrorDto> Errors);
