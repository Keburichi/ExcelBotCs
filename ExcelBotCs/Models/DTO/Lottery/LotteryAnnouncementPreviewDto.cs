namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One rendered announcement preview (spec §5.6, §5.9 Messages tab): the assembled post exactly as it would be
///     sent, the visible character count the editor shows against the 2,000-character budget, and the raw length that
///     counts the Discord markup.
/// </summary>
public sealed record LotteryAnnouncementPreviewDto(
    string Variant,
    string Text,
    int VisibleLength,
    int RawLength);
