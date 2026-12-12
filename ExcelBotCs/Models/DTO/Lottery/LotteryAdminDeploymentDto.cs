namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The deployment configuration the admin page only displays (spec §7): role, channel and emoji ids plus the web
///     base URL. None of it is admin-editable, so it never appears in the settings form.
/// </summary>
public sealed record LotteryAdminDeploymentDto(
    string LotteryChannelId,
    string LotteryMemberRoleId,
    string LotteryCustomEmojiId,
    string WebBaseUrl);
