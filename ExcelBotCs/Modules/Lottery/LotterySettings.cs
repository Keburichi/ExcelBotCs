using ExcelBotCs.Models.Database;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     The singleton, admin-editable operational settings document. Deployment config (tokens, channel ids) lives in
///     appsettings/env and is not stored here.
/// </summary>
public class LotterySettings : BaseEntity
{
    /// <summary>The only key the singleton document ever has.</summary>
    public const string SingletonKey = "lottery";

    public string Key { get; set; } = SingletonKey;

    /// <summary>
    ///     The admin-editable values, as stored: unvalidated, so a hand-edited document can hold a bad value that the
    ///     settings service repairs on read.
    /// </summary>
    public LotterySettingsValues Values { get; set; } = LotterySettingsValues.Defaults;

    /// <summary>Incremented on every save; mirrors the <c>lottery_settings_history</c> version.</summary>
    public int Version { get; set; }

    public ulong? UpdatedByDiscordId { get; set; }

    /// <summary>
    ///     The round key of the last scheduled dry-run tick. A dry run writes no round row, so without this marker the
    ///     planner would see that date as a missed slot and draw it live after the promotion (§12 step 7: "the first live
    ///     run is the next scheduled round"). Written only by the dry-run tick; never by the manual dry run.
    /// </summary>
    public LotteryRoundKey? LastDryRunRoundKey { get; set; }
}
