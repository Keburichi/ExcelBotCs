namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The newest audit row of <c>lottery_settings_history</c>, shown as "last settings change".</summary>
public sealed record LotteryAdminSettingsChangeDto(
    int Version,
    DateTime ChangedAtUtc,
    string? ActorDiscordId,
    IReadOnlyList<string> Fields);
