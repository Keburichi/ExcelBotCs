using Discord;
using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Tests.Services.Lottery;

/// <summary>
///     Discord.Net rejects a message whose <see cref="AllowedMentions" /> combines a parse flag with an id list of the
///     same kind, so every lottery post lists who may be pinged by id and leaves that flag off.
/// </summary>
public class LotteryAllowedMentionsTests
{
    [Fact]
    public void ForAnnouncement_AllowsTheMemberRoleByIdAndTheWinners()
    {
        var mentions = LotteryAllowedMentions.ForAnnouncement(555);

        mentions.RoleIds.ShouldBe([555UL]);
        mentions.AllowedTypes.ShouldBe(AllowedMentionTypes.Users);
        AssertAcceptedByDiscord(mentions);
    }

    [Fact]
    public void ForAnnouncement_WithoutAMemberRole_AllowsOnlyTheWinners()
    {
        var mentions = LotteryAllowedMentions.ForAnnouncement(0);

        mentions.RoleIds.ShouldBeEmpty();
        mentions.AllowedTypes.ShouldBe(AllowedMentionTypes.Users);
        AssertAcceptedByDiscord(mentions);
    }

    [Fact]
    public void ForReminder_AllowsOnlyTheAudienceUsers()
    {
        var mentions = LotteryAllowedMentions.ForReminder([11UL, 22UL]);

        mentions.UserIds.ShouldBe([11UL, 22UL]);
        mentions.RoleIds.ShouldBeEmpty();
        AssertAcceptedByDiscord(mentions);
    }

    [Fact]
    public void ForReminder_AnEmptyAudienceAllowsNothing()
    {
        var mentions = LotteryAllowedMentions.ForReminder([]);

        (mentions.AllowedTypes ?? AllowedMentionTypes.None).ShouldBe(AllowedMentionTypes.None);
        mentions.UserIds.ShouldBeEmpty();
    }

    [Fact]
    public void ForAdminAlert_AllowsOnlyTheAdminRole()
    {
        var mentions = LotteryAllowedMentions.ForAdminAlert(777);

        mentions.RoleIds.ShouldBe([777UL]);
        mentions.UserIds.ShouldBeEmpty();
        AssertAcceptedByDiscord(mentions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0UL)]
    public void ForAdminAlert_WithoutAnAdminRole_AllowsNothing(ulong? adminRoleId)
    {
        var mentions = LotteryAllowedMentions.ForAdminAlert(adminRoleId);

        (mentions.AllowedTypes ?? AllowedMentionTypes.None).ShouldBe(AllowedMentionTypes.None);
        mentions.RoleIds.ShouldBeEmpty();
    }

    /// <summary>The rule Discord.Net enforces before it sends a message.</summary>
    private static void AssertAcceptedByDiscord(AllowedMentions mentions)
    {
        var types = mentions.AllowedTypes ?? AllowedMentionTypes.None;

        if (types.HasFlag(AllowedMentionTypes.Roles))
            (mentions.RoleIds ?? []).ShouldBeEmpty();
        if (types.HasFlag(AllowedMentionTypes.Users))
            (mentions.UserIds ?? []).ShouldBeEmpty();
    }
}
