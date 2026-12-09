using Discord;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     The mention rules of the lottery posts. Discord rejects a parse flag together with an explicit id list of the
///     same kind ("The Roles flag is mutually exclusive with the list of Role Ids"), so a role or member that must be
///     pingable is listed by id and its flag stays off.
/// </summary>
public static class LotteryAllowedMentions
{
    /// <summary>
    ///     The weekly announcement: the configured lottery member role (when set) and the winners it mentions
    ///     (spec §5.6). No @everyone.
    /// </summary>
    public static AllowedMentions ForAnnouncement(ulong lotteryMemberRoleId)
    {
        return new AllowedMentions(AllowedMentionTypes.Users)
        {
            RoleIds = lotteryMemberRoleId != 0 ? [lotteryMemberRoleId] : []
        };
    }

    /// <summary>
    ///     The reminder: only the audience the composer rendered may be pinged; no roles, no @everyone and no stray
    ///     user id (spec §5.7, §11).
    /// </summary>
    public static AllowedMentions ForReminder(IReadOnlyCollection<ulong> mentionedUserIds)
    {
        return mentionedUserIds.Count == 0
            ? AllowedMentions.None
            : new AllowedMentions(AllowedMentionTypes.None) { UserIds = mentionedUserIds.ToList() };
    }

    /// <summary>An admin alert: only the admin role is mentionable, and nobody when it is unset (spec §5.10).</summary>
    public static AllowedMentions ForAdminAlert(ulong? adminRoleId)
    {
        return adminRoleId is { } roleId && roleId != 0
            ? new AllowedMentions(AllowedMentionTypes.None) { RoleIds = [roleId] }
            : AllowedMentions.None;
    }
}
