namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One opted-in member on the Schedule &amp; reminders tab. Names come from the member record when there is one; an
///     id with no member row is still listed (opt-in survives leaving the FC) but is not eligible to be pinged.
/// </summary>
public sealed record ReminderOptInDto(
    string DiscordId,
    string? DisplayName,
    bool IsCurrentMember,
    bool IsEligible,
    DateTime OptedInAtUtc);
